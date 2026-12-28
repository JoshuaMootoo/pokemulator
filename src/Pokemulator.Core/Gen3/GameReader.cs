using System.Buffers.Binary;
using System.Numerics;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Gen3;

/// <summary>Reads game state out of a running Gen 3 game.</summary>
public sealed class GameReader
{
    private const int PartySlots = 6;

    private readonly IGameMemory _memory;
    private readonly GameLayout _layout;

    private GameReader(IGameMemory memory, GameLayout layout)
    {
        _memory = memory;
        _layout = layout;
        Data = GameData.Load(memory, layout);
    }

    /// <summary>Names and evolutions, read from the player's own ROM.</summary>
    public GameData Data { get; }

    internal GameLayout Layout => _layout;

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

        if (ReadParty() is not { } party)
            return null;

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
            PartyIsBorrowed = Family.LendsPokemon(area, _memory.ReadU8(save1 + Tables.MapGroup), _memory.ReadU8(save1 + Tables.MapNumber)),
            Party = party,
            Enemy = inBattle ? ReadPokemon(_layout.EnemyParty, Gen3Pokemon.PartySize) : null,
            Badges = BitOperations.PopCount(badges),
            NextBoss = LevelCaps.NextBoss(badges, Family.FirstEliteFourFlag is { } league && ReadFlag(save1, league), ReadFlag(save1, Family.GameClearFlag)),
            Difficulty = _layout.Difficulty != 0 ? _memory.ReadU8(_layout.Difficulty) : 0,
            HasPokeBalls = HasPokeBalls(save1),
        };
    }

    /// <summary>Everything in the PC. Slow enough that it should not run every frame.</summary>
    public IReadOnlyList<Gen3Pokemon> ReadBoxes()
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

    /// <summary>The full details of a Pokemon in the party or PC, or null if it is in neither.</summary>
    public PokemonSheet? ReadSheet(string key)
    {
        Span<byte> data = stackalloc byte[Gen3Pokemon.PartySize];
        if (FindInParty(key, data) is not null)
            return PokemonSheet.Read(_memory, _layout, Data, data);

        data = data[..Gen3Pokemon.BoxSize];
        return FindInBoxes(key, data) is not null ? PokemonSheet.Read(_memory, _layout, Data, data) : null;
    }

    /// <summary>
    /// Renames a Pokemon in the party or PC. An empty name gives it back its species name. Refuses unless the player
    /// is free to walk around, because battles and menus keep their own copies of names.
    /// </summary>
    public bool TryRename(string key, string name)
    {
        if (name.Length > Gen3Pokemon.NicknameLength || !Gen3Text.CanEncode(name)
            || Read() is not { PlayerIsFree: true, PartyIsBorrowed: false })
            return false;

        Span<byte> data = stackalloc byte[Gen3Pokemon.PartySize];
        if ((FindInParty(key, data) ?? FindInBoxes(key, data[..Gen3Pokemon.BoxSize])) is not { } address
            || !TryDecode(data[..Gen3Pokemon.BoxSize], out Gen3Pokemon? pokemon) || pokemon!.IsEgg)
            return false;

        Span<byte> encoded = stackalloc byte[Gen3Pokemon.NicknameLength];
        encoded.Fill(Gen3Text.Terminator);
        if (string.IsNullOrWhiteSpace(name))
            _memory.Read(_layout.SpeciesNames + (uint)pokemon.Species * Tables.SpeciesNameLength, encoded);
        else
            Gen3Text.Encode(name).CopyTo(encoded);
        _memory.Write(address + Gen3Pokemon.NicknameOffset, encoded);
        return true;
    }

    /// <summary>
    /// Swaps two party members in the running game. Refuses unless the player is free to walk around, because
    /// battles, menus and conversations remember party positions.
    /// </summary>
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
        const int slotsPerBox = 30;
        if (_layout.PackedBoxes.Length > 0)
            return _layout.PackedBoxes.SelectMany(box => Enumerable.Range(0, slotsPerBox).Select(slot => box + (uint)(slot * Gen3Pokemon.PackedSize)));
        return Locate(_layout.PokemonStorage) is { } storage
            ? Enumerable.Range(0, Tables.BoxSlots).Select(slot => storage + Tables.Boxes + (uint)(slot * Gen3Pokemon.BoxSize)) : [];
    }

    private Gen3Pokemon? ReadBoxSlot(uint address, Span<byte> data)
    {
        if (_layout.PackedBoxes.Length > 0)
        {
            Span<byte> packed = stackalloc byte[Gen3Pokemon.PackedSize];
            _memory.Read(address, packed);
            Gen3Pokemon.Expand(packed, data);
        }
        else
        {
            _memory.Read(address, data);
        }
        return !Gen3Pokemon.IsEmpty(data) && TryDecode(data, out Gen3Pokemon? pokemon) ? pokemon : null;
    }

    private bool TryDecode(ReadOnlySpan<byte> data, out Gen3Pokemon? pokemon) =>
        Gen3Pokemon.TryDecode(data, Family.PokemonFormat, out pokemon);

    private List<Gen3Pokemon>? ReadParty()
    {
        var party = new List<Gen3Pokemon>(PartySlots);
        Span<byte> data = stackalloc byte[Gen3Pokemon.PartySize];
        for (uint slot = 0; slot < PartySlots; slot++)
        {
            _memory.Read(_layout.PlayerParty + slot * Gen3Pokemon.PartySize, data);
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
        const uint hpOffset = 86;
        Span<byte> data = stackalloc byte[Gen3Pokemon.PartySize];
        foreach (string key in keys)
        {
            if (FindInParty(key, data) is { } address && BinaryPrimitives.ReadUInt16LittleEndian(data[(int)hpOffset..]) != 0)
                _memory.Write(address + hpOffset, [0, 0]);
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
