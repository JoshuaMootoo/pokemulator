using System.Buffers.Binary;
using System.Numerics;
using Pokemulator.Core.Emulation;
using A = Pokemulator.Core.Emerald.EmeraldAddresses;

namespace Pokemulator.Core.Emerald;

/// <summary>Reads game state out of a running copy of Pokemon Emerald (USA).</summary>
public sealed class EmeraldReader
{
    private const int PartySlots = 6;

    private readonly IGameMemory _memory;

    private EmeraldReader(IGameMemory memory)
    {
        _memory = memory;
        Data = EmeraldData.Load(memory);
    }

    /// <summary>Names and evolutions, read from the player's own ROM.</summary>
    public EmeraldData Data { get; }

    /// <summary>Returns null when the loaded game is not one the tracker understands.</summary>
    public static EmeraldReader? TryCreate(IGameMemory memory)
    {
        Span<byte> code = stackalloc byte[4];
        memory.Read(A.GameCode, code);
        if (!code.SequenceEqual("BPEE"u8) || memory.ReadU8(A.Revision) != 0)
            return null;

        // ROM hacks often keep Emerald's game code but move everything. Check a table is where we expect.
        // A whole-file hash would be stricter, but would reject every randomised ROM. Ignore case because
        // the Universal Pokemon Randomizer has an option that rewrites names as "Bulbasaur".
        Span<byte> name = stackalloc byte[A.SpeciesNameLength];
        memory.Read(A.SpeciesNames + A.SpeciesNameLength, name);
        return Gen3Text.Decode(name).Equals("BULBASAUR", StringComparison.OrdinalIgnoreCase) ? new EmeraldReader(memory) : null;
    }

    /// <summary>Returns null while no save is loaded or the game is part way through updating its data.</summary>
    public GameSnapshot? Read()
    {
        uint save1 = _memory.ReadU32(A.SaveBlock1Pointer);
        uint save2 = _memory.ReadU32(A.SaveBlock2Pointer);
        if (!IsWorkRam(save1) || !IsWorkRam(save2))
            return null;

        uint trainerId = _memory.ReadU32(save2 + A.TrainerId);
        if (trainerId == 0)
            return null;

        if (ReadParty() is not { } party)
            return null;

        bool inBattle = (_memory.ReadU8(A.MainInBattle) & 0b10) != 0;
        int area = _memory.ReadU8(A.MapHeaderSection);
        Span<byte> name = stackalloc byte[A.PlayerNameLength];
        _memory.Read(save2 + A.PlayerName, name);

        byte badges = ReadBadges(save1);
        bool inOverworld = !inBattle && _memory.ReadU32(A.MainCallback2) == A.OverworldCallback;

        return new GameSnapshot
        {
            TrainerId = trainerId,
            PlayerName = Gen3Text.Decode(name),
            Area = area,
            InOverworld = inOverworld,
            PlayerIsFree = inOverworld && _memory.ReadU8(A.FieldControlsLocked) == 0,
            InBattle = inBattle,
            BattleTypes = (BattleTypes)_memory.ReadU32(A.BattleTypeFlags),
            BattleOutcome = (BattleOutcome)_memory.ReadU8(A.BattleOutcome),
            PartyIsBorrowed = area == A.BattleFrontierArea
                || A.IsBattleTent(_memory.ReadU8(save1 + A.MapGroup), _memory.ReadU8(save1 + A.MapNumber)),
            Party = party,
            Enemy = inBattle ? ReadPokemon(A.EnemyParty, Gen3Pokemon.PartySize) : null,
            Badges = BitOperations.PopCount(badges),
            NextBoss = LevelCaps.NextBoss(badges, ReadFlag(save1, A.FirstEliteFourFlag), ReadFlag(save1, A.GameClearFlag)),
            HasPokeBalls = HasPokeBalls(save1),
        };
    }

    /// <summary>Everything in the PC. Slow enough that it should not run every frame.</summary>
    public IReadOnlyList<Gen3Pokemon> ReadBoxes()
    {
        uint storage = _memory.ReadU32(A.PokemonStoragePointer);
        if (!IsWorkRam(storage))
            return [];

        var boxed = new List<Gen3Pokemon>();
        for (uint slot = 0; slot < A.BoxSlots; slot++)
        {
            if (ReadPokemon(storage + A.Boxes + slot * Gen3Pokemon.BoxSize, Gen3Pokemon.BoxSize) is { } pokemon)
                boxed.Add(pokemon);
        }
        return boxed;
    }

    /// <summary>The full details of a Pokemon in the party or PC, or null if it is in neither.</summary>
    public PokemonSheet? ReadSheet(string key)
    {
        Span<byte> data = stackalloc byte[Gen3Pokemon.PartySize];
        if (FindInParty(key, data) is not null)
            return PokemonSheet.Read(_memory, Data, data);

        data = data[..Gen3Pokemon.BoxSize];
        return FindInBoxes(key, data) is not null ? PokemonSheet.Read(_memory, Data, data) : null;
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
            || !Gen3Pokemon.TryDecode(data[..Gen3Pokemon.BoxSize], out Gen3Pokemon? pokemon) || pokemon!.IsEgg)
            return false;

        Span<byte> encoded = stackalloc byte[Gen3Pokemon.NicknameLength];
        encoded.Fill(Gen3Text.Terminator);
        if (string.IsNullOrWhiteSpace(name))
            _memory.Read(A.SpeciesNames + (uint)pokemon.Species * A.SpeciesNameLength, encoded);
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
            uint address = A.PlayerParty + slot * Gen3Pokemon.PartySize;
            _memory.Read(address, data);
            if (!Gen3Pokemon.IsEmpty(data) && Gen3Pokemon.TryDecode(data, out Gen3Pokemon? pokemon) && pokemon!.Key == key)
                return address;
        }
        return null;
    }

    private uint? FindInBoxes(string key, Span<byte> data)
    {
        uint storage = _memory.ReadU32(A.PokemonStoragePointer);
        if (!IsWorkRam(storage))
            return null;
        for (uint slot = 0; slot < A.BoxSlots; slot++)
        {
            uint address = storage + A.Boxes + slot * Gen3Pokemon.BoxSize;
            _memory.Read(address, data);
            if (!Gen3Pokemon.IsEmpty(data) && Gen3Pokemon.TryDecode(data, out Gen3Pokemon? pokemon) && pokemon!.Key == key)
                return address;
        }
        return null;
    }

    private List<Gen3Pokemon>? ReadParty()
    {
        var party = new List<Gen3Pokemon>(PartySlots);
        Span<byte> data = stackalloc byte[Gen3Pokemon.PartySize];
        for (uint slot = 0; slot < PartySlots; slot++)
        {
            _memory.Read(A.PlayerParty + slot * Gen3Pokemon.PartySize, data);
            if (Gen3Pokemon.IsEmpty(data))
                continue;
            if (!Gen3Pokemon.TryDecode(data, out Gen3Pokemon? pokemon))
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
        return !Gen3Pokemon.IsEmpty(data) && Gen3Pokemon.TryDecode(data, out Gen3Pokemon? pokemon) ? pokemon : null;
    }

    /// <summary>One bit for each gym, in order.</summary>
    private byte ReadBadges(uint save1) =>
        (byte)(_memory.ReadU16(save1 + A.Flags + A.FirstBadgeFlag / 8) >> (A.FirstBadgeFlag % 8));

    private bool ReadFlag(uint save1, int flag) =>
        (_memory.ReadU8(save1 + A.Flags + (uint)flag / 8) >> (flag % 8) & 1) != 0;

    /// <summary>Turns off the offer to switch Pokemon after beating one of a trainer's.</summary>
    internal void UseSetMode()
    {
        uint save2 = _memory.ReadU32(A.SaveBlock2Pointer);
        if (!IsWorkRam(save2))
            return;
        ushort options = _memory.ReadU16(save2 + A.Options);
        if ((options & A.SetModeOption) != 0)
            return;
        options |= A.SetModeOption;
        _memory.Write(save2 + A.Options, [(byte)options, (byte)(options >> 8)]);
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
        for (uint slot = 0; slot < A.PokeBallsPocketSlots; slot++)
        {
            if (_memory.ReadU16(save1 + A.PokeBallsPocket + slot * 4) != 0)
                return true;
        }
        return false;
    }

    private static bool IsWorkRam(uint address) => address is >= 0x02000000 and < 0x02040000;
}
