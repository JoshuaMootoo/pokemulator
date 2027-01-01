using System.Buffers.Binary;
using System.Numerics;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Gen3;

/// <summary>Reads game state out of a running Gen 3 game.</summary>
public sealed class GameReader : IGameReader
{
    private const int PartySlots = 6;
    private const uint HpOffset = 86;

    private readonly IGameMemory _memory;
    private readonly GameLayout _layout;
    private readonly MenuReader? _menus;

    private GameReader(IGameMemory memory, GameLayout layout)
    {
        _memory = memory;
        _layout = layout;
        _menus = layout.Menus is { } menus ? new MenuReader(memory, layout, menus) : null;
        Data = DataLoader.Load(memory, layout);
    }

    public GameData Data { get; }

    internal GameLayout Layout => _layout;

    public bool HasTouchMenus => _menus is not null;

    public OpenMenu? ReadMenu() => _menus?.Read();

    private GameFamily Family => _layout.Family;

    /// <summary>Returns null when the loaded game is not one the tracker understands.</summary>
    public static GameReader? TryCreate(IGameMemory memory) =>
        GameLayout.For(memory) is { } layout ? new GameReader(memory, layout) : null;

    /// <summary>Returns null while no save is loaded, or the game is replaying old events, or it is part way through updating its data.</summary>
    public GameSnapshot? Read()
    {
        if (Locate(_layout.SaveBlock1) is not { } save1 || Locate(_layout.SaveBlock2) is not { } save2)
            return null;

        const byte replaying = 2, replayingLast = 3;
        if (_layout.QuestLogState != 0 && _memory.ReadU8(_layout.QuestLogState) is replaying or replayingLast)
            return null;

        uint trainerId = _memory.ReadU32(save2 + Tables.TrainerId);
        if (trainerId == 0)
            return null;

        if (ReadParty(_layout.PlayerParty) is not { } party)
            return null;

        const ushort underWay = 2;
        bool inLesson = Family.CatchingLessonStep is { } step && _memory.ReadU16(save1 + step) == underWay;
        // The game keeps the player's own party in the save until the lesson is over. Just before it starts, that is still an old one.
        if (inLesson && ReadParty(save1 + Tables.SavedParty) is { Count: > 0 } own && party.Count > 0 && own[0].Key != party[0].Key)
            party = own;

        bool inBattle = (_memory.ReadU8(_layout.Main + Family.InBattle) & 0b10) != 0;
        int area = _memory.ReadU8(_layout.MapHeader + Tables.MapSectionOffset);
        Span<byte> name = stackalloc byte[Tables.PlayerNameLength];
        _memory.Read(save2 + Tables.PlayerName, name);

        byte badges = ReadBadges(save1);
        // Function pointers have bit 0 set to mean Thumb code.
        bool inOverworld = !inBattle && _memory.ReadU32(_layout.Main + 4) == (_layout.Overworld | 1);

        return new GameSnapshot
        {
            TrainerId = trainerId,
            PlayerName = Gen3Text.Decode(name),
            Area = area,
            InOverworld = inOverworld,
            PlayerIsFree = inOverworld && _memory.ReadU8(_layout.FieldControlsLocked) == 0,
            InBattle = inBattle,
            BattleTypes = Family.BattleTypes(_memory.ReadU32(_layout.BattleTypeFlags)) | (Family.RaidBattleFlag is { } raid && ReadFlag(save1, raid) ? BattleTypes.Raid : 0),
            BattleOutcome = (BattleOutcome)_memory.ReadU8(_layout.BattleOutcome),
            PartyIsBorrowed = inLesson || Family.LendsPokemon(area, _memory.ReadU8(save1 + Tables.MapGroup), _memory.ReadU8(save1 + Tables.MapNumber)),
            Party = party,
            Enemy = inBattle ? ReadPokemon(_layout.EnemyParty, Gen3Pokemon.PartySize) : null,
            Badges = BitOperations.PopCount(badges),
            NextBoss = LevelCaps.NextBoss(badges, Family.FirstEliteFourFlag is { } league && ReadFlag(save1, league), ReadFlag(save1, Family.GameClearFlag)),
            BattleText = inBattle ? ReadBattleText() : null,
            Difficulty = _layout.Difficulty != 0 ? _memory.ReadU8(_layout.Difficulty) : 0,
            HasPokeBalls = HasPokeBalls(save1),
        };
    }

    private string ReadBattleText()
    {
        const int longest = 160;
        Span<byte> text = stackalloc byte[longest];
        _memory.Read(_layout.BattleText, text);
        return Gen3Text.Decode(text);
    }

    public IReadOnlyList<Pokemon> ReadBoxes()
    {
        var boxed = new List<Gen3Pokemon>();
        Span<byte> data = stackalloc byte[Gen3Pokemon.BoxSize];
        foreach (uint address in BoxSlots())
        {
            if (ReadBoxSlot(address, data) is { } pokemon)
                boxed.Add(pokemon);
        }
        return boxed;
    }

    public PokemonSheet? ReadSheet(string key)
    {
        Span<byte> data = stackalloc byte[Gen3Pokemon.PartySize];
        if (FindInParty(key, data) is not null)
            return SheetReader.Read(_memory, _layout, Data, data);

        data = data[..Gen3Pokemon.BoxSize];
        return FindInBoxes(key, data) is not null ? SheetReader.Read(_memory, _layout, Data, data) : null;
    }

    public (int Reached, int Next)? ExperienceAround(int species, int level) => SheetReader.ExperienceAround(_memory, _layout, species, level);

    public bool CanEncode(string name) => Gen3Text.CanEncode(name);

    public bool TryRename(string key, string name)
    {
        if (name.Length > Pokemon.NicknameLength || !CanEncode(name)
            || Read() is not { PlayerIsFree: true, PartyIsBorrowed: false })
            return false;

        Span<byte> data = stackalloc byte[Gen3Pokemon.PartySize];
        if ((FindInParty(key, data) ?? FindInBoxes(key, data[..Gen3Pokemon.BoxSize])) is not { } address
            || !TryDecode(data[..Gen3Pokemon.BoxSize], out Gen3Pokemon? pokemon) || pokemon!.IsEgg)
            return false;

        Span<byte> encoded = stackalloc byte[Pokemon.NicknameLength];
        encoded.Fill(Gen3Text.Terminator);
        if (string.IsNullOrWhiteSpace(name))
            _memory.Read(_layout.SpeciesNames + (uint)pokemon.Species * Tables.SpeciesNameLength, encoded);
        else
            Gen3Text.Encode(name).CopyTo(encoded);
        _memory.Write(address + Gen3Pokemon.NicknameOffset, encoded);
        return true;
    }

    public bool TrySwapParty(string firstKey, string secondKey)
    {
        if (Read() is not { PlayerIsFree: true, PartyIsBorrowed: false })
            return false;

        Span<byte> first = stackalloc byte[Gen3Pokemon.PartySize], second = stackalloc byte[Gen3Pokemon.PartySize];
        if (FindInParty(firstKey, first) is not { } firstAddress || FindInParty(secondKey, second) is not { } secondAddress)
            return false;
        _memory.Write(firstAddress, second);
        _memory.Write(secondAddress, first);
        return true;
    }

    public IReadOnlyList<PcBox> ReadStorage()
    {
        if (_layout.PartyCount == 0 || Locate(_layout.PokemonStorage) is not { } storage)
            return [];

        var boxes = new List<PcBox>(Tables.BoxCount);
        Span<byte> name = stackalloc byte[Tables.BoxNameLength], data = stackalloc byte[Gen3Pokemon.BoxSize], blocks = stackalloc byte[Gen3Pokemon.BlocksSize];
        foreach (uint[] slots in BoxSlots().Chunk(Tables.SlotsPerBox))
        {
            var pokemon = new Pokemon?[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                if (ReadBoxSlot(slots[i], data) is { } found && Gen3Pokemon.TryReadBlocks(data, Family.PokemonFormat, blocks))
                    pokemon[i] = found with { Level = SheetReader.LevelOf(_memory, _layout, found.Species, BinaryPrimitives.ReadUInt32LittleEndian(blocks[4..])) };
            }
            _memory.Read(IsPacked ? _layout.PackedBoxNames[boxes.Count] : storage + Tables.BoxNames + (uint)(boxes.Count * Tables.BoxNameLength), name);
            boxes.Add(new PcBox(Gen3Text.Decode(name), pokemon));
        }
        return boxes;
    }

    public BoxMoveResult TryMove(BoxMove move)
    {
        if (_layout.PartyCount == 0 || Read() is not { PlayerIsFree: true, PartyIsBorrowed: false } game)
            return BoxMoveResult.Busy;

        int count = game.Party.Count;
        if (_memory.ReadU8(_layout.PartyCount) != count)
            return BoxMoveResult.Busy;

        Span<byte> leaving = stackalloc byte[Gen3Pokemon.PartySize], boxed = stackalloc byte[Gen3Pokemon.BoxSize], joining = stackalloc byte[Gen3Pokemon.PartySize];
        uint partyPlace = _layout.PlayerParty + (uint)count * Gen3Pokemon.PartySize, boxPlace = 0;
        if (move.PartyKey is not null)
        {
            if (FindInParty(move.PartyKey, leaving) is not { } found)
                return BoxMoveResult.Gone;
            if (HoldsMail(leaving))
                return BoxMoveResult.HoldsMail;
            partyPlace = found;
        }
        else if (count >= PartySlots)
        {
            return BoxMoveResult.PartyFull;
        }

        if (move.BoxedKey is not null)
        {
            if (FindInBoxes(move.BoxedKey, boxed) is not { } found || !SheetReader.TryAddPartyData(_memory, _layout, Data, boxed, joining))
                return BoxMoveResult.Gone;
            boxPlace = found;
            if (move.Hp is { } hp && hp < BinaryPrimitives.ReadUInt16LittleEndian(joining[(int)HpOffset..]))
                BinaryPrimitives.WriteUInt16LittleEndian(joining[(int)HpOffset..], (ushort)hp);
        }
        else if (BoxSlots().Skip(move.Box * Tables.SlotsPerBox).Take(Tables.SlotsPerBox).FirstOrDefault(IsFree) is not 0 and var free)
        {
            boxPlace = free;
        }
        else
        {
            return BoxMoveResult.BoxFull;
        }

        // An empty place is all zeros, so this also clears the one a Pokemon is withdrawn from.
        WriteBoxSlot(boxPlace, leaving[..Gen3Pokemon.BoxSize]);
        if (move.BoxedKey is not null)
        {
            _memory.Write(partyPlace, joining);
            if (move.PartyKey is null)
                _memory.Write(_layout.PartyCount, [(byte)(count + 1)]);
            return BoxMoveResult.Done;
        }

        uint last = _layout.PlayerParty + (uint)(count - 1) * Gen3Pokemon.PartySize;
        for (; partyPlace < last; partyPlace += Gen3Pokemon.PartySize)
        {
            _memory.Read(partyPlace + Gen3Pokemon.PartySize, joining);
            _memory.Write(partyPlace, joining);
        }
        joining.Clear();
        _memory.Write(last, joining);
        _memory.Write(_layout.PartyCount, [(byte)(count - 1)]);
        return BoxMoveResult.Done;
    }

    private bool IsFree(uint boxSlot)
    {
        Span<byte> data = stackalloc byte[Gen3Pokemon.BoxSize];
        ReadRawBoxSlot(boxSlot, data);
        return IsClearedSlot(data);
    }

    private bool HoldsMail(ReadOnlySpan<byte> data)
    {
        Span<byte> blocks = stackalloc byte[Gen3Pokemon.BlocksSize];
        return Gen3Pokemon.TryReadBlocks(data, Family.PokemonFormat, blocks)
            && BinaryPrimitives.ReadUInt16LittleEndian(blocks[2..]) is >= Tables.FirstMail and <= Tables.LastMail;
    }

    private uint? FindInParty(string key, Span<byte> data)
    {
        for (uint slot = 0; slot < PartySlots; slot++)
        {
            uint address = _layout.PlayerParty + slot * Gen3Pokemon.PartySize;
            _memory.Read(address, data);
            if (!Gen3Pokemon.IsEmpty(data) && TryDecode(data, out Gen3Pokemon? pokemon) && pokemon!.Key == key)
                return address;
        }
        return null;
    }

    private uint? FindInBoxes(string key, Span<byte> data)
    {
        foreach (uint address in BoxSlots())
        {
            if (ReadBoxSlot(address, data)?.Key == key)
                return address;
        }
        return null;
    }

    /// <summary>The address of every place in the PC.</summary>
    private IEnumerable<uint> BoxSlots()
    {
        if (IsPacked)
            return _layout.PackedBoxes.SelectMany(box => Enumerable.Range(0, Tables.SlotsPerBox).Select(slot => box + (uint)(slot * Gen3Pokemon.PackedSize)));
        return Locate(_layout.PokemonStorage) is { } storage
            ? Enumerable.Range(0, Tables.BoxCount * Tables.SlotsPerBox).Select(slot => storage + Tables.Boxes + (uint)(slot * Gen3Pokemon.BoxSize)) : [];
    }

    private bool IsPacked => _layout.PackedBoxes.Length > 0;

    private Gen3Pokemon? ReadBoxSlot(uint address, Span<byte> data)
    {
        ReadRawBoxSlot(address, data);
        return !Gen3Pokemon.IsEmpty(data) && TryDecode(data, out Gen3Pokemon? pokemon) ? pokemon : null;
    }

    private void ReadRawBoxSlot(uint address, Span<byte> data)
    {
        if (IsPacked)
        {
            Span<byte> packed = stackalloc byte[Gen3Pokemon.PackedSize];
            _memory.Read(address, packed);
            Gen3Pokemon.Expand(packed, data);
        }
        else
        {
            _memory.Read(address, data);
        }
    }

    private void WriteBoxSlot(uint address, ReadOnlySpan<byte> data)
    {
        if (!IsPacked)
        {
            _memory.Write(address, data);
            return;
        }
        Span<byte> packed = stackalloc byte[Gen3Pokemon.PackedSize];
        Gen3Pokemon.Pack(data, packed);
        _memory.Write(address, packed);
    }

    private bool TryDecode(ReadOnlySpan<byte> data, out Gen3Pokemon? pokemon) =>
        Gen3Pokemon.TryDecode(data, Family.PokemonFormat, out pokemon);

    private List<Gen3Pokemon>? ReadParty(uint address)
    {
        var party = new List<Gen3Pokemon>(PartySlots);
        Span<byte> data = stackalloc byte[Gen3Pokemon.PartySize];
        for (uint slot = 0; slot < PartySlots; slot++)
        {
            _memory.Read(address + slot * Gen3Pokemon.PartySize, data);
            if (Gen3Pokemon.IsEmpty(data))
                continue;
            if (!TryDecode(data, out Gen3Pokemon? pokemon))
            {
                // The game clears a slot without zeroing every byte, leaving species 0.
                if (IsClearedSlot(data))
                    continue;
                return null;
            }
            party.Add(pokemon!);
        }
        return party;
    }

    private static bool IsClearedSlot(ReadOnlySpan<byte> data) =>
        BinaryPrimitives.ReadUInt64LittleEndian(data) == 0; // No personality and no trainer.

    private Gen3Pokemon? ReadPokemon(uint address, int size)
    {
        Span<byte> data = stackalloc byte[size];
        _memory.Read(address, data);
        return !Gen3Pokemon.IsEmpty(data) && TryDecode(data, out Gen3Pokemon? pokemon) ? pokemon : null;
    }

    /// <summary>One bit for each gym, in order.</summary>
    private byte ReadBadges(uint save1) =>
        (byte)(_memory.ReadU16(save1 + Family.Flags + (uint)Family.FirstBadgeFlag / 8) >> (Family.FirstBadgeFlag % 8));

    private bool ReadFlag(uint save1, int flag) =>
        (_memory.ReadU8(save1 + Family.Flags + (uint)flag / 8) >> (flag % 8) & 1) != 0;

    /// <summary>Turns off the offer to switch Pokemon after beating one of a trainer's.</summary>
    internal void UseSetMode()
    {
        if (Locate(_layout.SaveBlock2) is not { } save2)
            return;
        ushort options = _memory.ReadU16(save2 + Tables.Options);
        if ((options & Tables.SetModeOption) != 0)
            return;
        options |= Tables.SetModeOption;
        _memory.Write(save2 + Tables.Options, [(byte)options, (byte)(options >> 8)]);
    }

    /// <summary>Takes away any HP the given party members have been healed.</summary>
    internal void KeepFainted(IReadOnlyCollection<string> keys)
    {
        Span<byte> data = stackalloc byte[Gen3Pokemon.PartySize];
        foreach (string key in keys)
        {
            if (FindInParty(key, data) is { } address && BinaryPrimitives.ReadUInt16LittleEndian(data[(int)HpOffset..]) != 0)
                _memory.Write(address + HpOffset, [0, 0]);
        }
    }

    private bool HasPokeBalls(uint save1)
    {
        uint pocket = _layout.PokeBalls != 0 ? _layout.PokeBalls : save1 + Family.PokeBallsPocket;
        for (uint slot = 0; slot < Family.PokeBallsPocketSlots; slot++)
        {
            if (_memory.ReadU16(pocket + slot * 4) != 0)
                return true;
        }
        return false;
    }

    /// <summary>Finds part of the save, or returns null while the game is still setting it up.</summary>
    private uint? Locate(uint block)
    {
        uint address = Family.SaveMoves ? _memory.ReadU32(block) : block;
        return Tables.IsWorkRam(address) ? address : null;
    }
}
