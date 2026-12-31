using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen5;

/// <summary>Reads game state out of a running Gen 5 game.</summary>
internal sealed class Gen5Reader : IGameReader
{
    private const int PartySlots = DsParty.Slots, SlotsPerBox = 30, BoxNameSize = 40, BoxCount = 24, League = 8;
    private const uint PartyStart = 8;

    // Within the object everything hangs from.
    private const uint Processes = 0x08, CurrentEvent = 0x18, PlayerData = 0x1C, Field = 0x20;

    // Within the player's data.
    private const uint CurrentMap = 0x114, LastItems = 0x18C, EventWork = 0x1AC, LastBattleResult = 0x1BC;

    // Numbers of the save's parts.
    private const int BoxNamesPart = 0, FirstBox = 1, BagPart = 0x19, PartyPart = 0x1A, PlayerPart = 0x1B, BadgePart = 0x34;

    // Within the part about the boxes.
    private const uint BoxNames = 4, UnlockedBoxes = 0x3DD;

    // Within the player's part of the save.
    private const uint PlayerName = 4, PlayerTrainerId = 0x14, Badges = 4;
    private const int PlayerNameSize = 16;
    private const ushort SetModeOption = 1 << 6;

    private const int GameCompletedFlag = 0x960;

    /// <summary>Tells a battle that the party and boxes are full. The game then says so when a ball is used.</summary>
    private const byte NoRoom = 0x40;

    private readonly IGameMemory _memory;
    private readonly Gen5Layout _layout;
    private readonly Gen5Tables _tables;
    private bool _battleEnding;
    private uint _markedBattle;
    private BattleOutcome _outcome;

    private Gen5Reader(IGameMemory memory, Gen5Layout layout, NdsRom rom)
    {
        _memory = memory;
        _layout = layout;
        _tables = new Gen5Tables(rom, layout);
    }

    public GameData Data => _tables.Data;

    /// <summary>Returns null when the loaded game is not one the tracker understands.</summary>
    public static Gen5Reader? TryCreate(IGameMemory memory, NdsRom rom) =>
        Gen5Layout.For(rom.GameCode) is { } layout ? new Gen5Reader(memory, layout, rom) : null;

    internal Gen5Layout Layout => _layout;

    /// <summary>Returns null while no save is loaded, a battle is starting or ending, or the game is part way through updating its data.</summary>
    public GameSnapshot? Read()
    {
        if (Follow(_layout.GameSystem) is not { } system || Follow(system + PlayerData) is not { } data
            || FindPart(PlayerPart) is not { } player || FindPart(PartyPart) is not { } party || FindPart(BadgePart) is not { } badgePart
            || Follow(data + EventWork) is not { } events)
            return null;

        uint trainerId = _memory.ReadU32(player + PlayerTrainerId);
        if (trainerId == 0 || _tables.AreaOf(_memory.ReadU16(data + CurrentMap)) is not { } area || ReadParty(party) is not { } members)
            return null;

        bool inBattle = FindBattle() is not null;
        bool inOverworld = !inBattle && Follow(system + Field) is not null;
        byte badges = _memory.ReadU8(badgePart + Badges);
        int badgeCount = _tables.Data.BadgeCount;
        int earned = Enumerable.Range(0, badgeCount).Count(gym => HasBadge(badges, gym));
        bool hasPokeBalls = HasPokeBalls();

        Battle? battle = null;
        if (inBattle)
        {
            bool nothingYet = earned == 0 && !hasPokeBalls && area == _tables.AreaOf(_layout.StarterMap);
            battle = ReadBattle(members, nothingYet);
            if (battle is null)
                return null;
            _battleEnding = true;
            _outcome = BattleOutcome.None;
        }
        else if (_battleEnding)
        {
            // The game puts the party back and notes the result only once the battle has been cleared away.
            if (!inOverworld)
                return null;
            _battleEnding = false;
            _outcome = OutcomeOf(_memory.ReadU32(data + LastBattleResult));
        }

        Span<byte> name = stackalloc byte[PlayerNameSize];
        _memory.Read(player + PlayerName, name);
        return new GameSnapshot
        {
            TrainerId = trainerId,
            PlayerName = Gen5Text.Decode(name),
            Area = area,
            InOverworld = inOverworld,
            PlayerIsFree = inOverworld && _memory.ReadU32(system + CurrentEvent) == 0,
            InBattle = inBattle,
            BattleTypes = battle?.Types ?? BattleTypes.None,
            BattleOutcome = _outcome,
            BattleText = battle?.Text,
            Party = battle?.Party ?? members,
            Enemy = battle?.Enemy,
            OtherEnemy = battle?.OtherEnemy,
            Badges = earned,
            NextBoss = Enumerable.Range(0, badgeCount).Where(gym => !HasBadge(badges, gym)).Select(gym => (int?)gym).FirstOrDefault()
                ?? (ReadFlag(events, GameCompletedFlag) ? null : League),
            Difficulty = ReadDifficulty(),
            HasPokeBalls = hasPokeBalls,
        };
    }

    public IReadOnlyList<Pokemon> ReadBoxes()
    {
        var boxed = new List<Pokemon>();
        Span<byte> data = stackalloc byte[Gen5Pokemon.BoxSize];
        foreach (uint address in BoxSlots())
        {
            _memory.Read(address, data);
            if (Gen5Pokemon.TryDecode(data, out Gen5Pokemon? pokemon))
                boxed.Add(pokemon!);
        }
        return boxed;
    }

    public PokemonSheet? ReadSheet(string key)
    {
        if (Find(key) is not { } found)
            return null;
        var data = new byte[found.InParty ? Gen5Pokemon.PartySize : Gen5Pokemon.BoxSize];
        _memory.Read(found.Address, data);
        return Gen5Sheet.Read(_tables, data);
    }

    public (int Reached, int Next)? ExperienceAround(int species, int level) => Gen5Sheet.ExperienceAround(_tables, species, level);

    public bool CanEncode(string name) => Gen5Text.CanEncode(name);

    public bool TryRename(string key, string name)
    {
        if (name.Length > Pokemon.NicknameLength || !CanEncode(name) || Read() is not { PlayerIsFree: true } || Find(key) is not { } found)
            return false;
        Span<byte> data = stackalloc byte[Gen5Pokemon.BoxSize];
        _memory.Read(found.Address, data);
        if (!Gen5Pokemon.TryDecode(data, out Gen5Pokemon? pokemon) || pokemon!.IsEgg)
            return false;

        bool nicknamed = !string.IsNullOrWhiteSpace(name);
        if (!Gen5Pokemon.TryRename(data, Gen5Text.Encode(nicknamed ? name : _tables.RawSpeciesNames[pokemon.Species]), nicknamed))
            return false;
        _memory.Write(found.Address, data);
        return true;
    }

    public bool TrySwapParty(string firstKey, string secondKey)
    {
        if (Read() is not { PlayerIsFree: true } || Find(firstKey) is not { InParty: true } first || Find(secondKey) is not { InParty: true } second)
            return false;
        return FindParty() is { } party && party.TrySwap(first.Address, second.Address);
    }

    public IReadOnlyList<PcBox> ReadStorage()
    {
        if (FindPart(BoxNamesPart) is not { } about)
            return [];
        // The player starts with some of the boxes and gets the rest later.
        int unlocked = _memory.ReadU8(about + UnlockedBoxes);
        uint names = about + BoxNames;
        var boxes = new List<PcBox>();
        Span<byte> name = stackalloc byte[BoxNameSize];
        var data = new byte[Gen5Pokemon.BoxSize];
        foreach (uint[] places in BoxSlots().Chunk(SlotsPerBox).Take(unlocked))
        {
            var slots = new Pokemon?[places.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                _memory.Read(places[i], data);
                if (Gen5Sheet.Read(_tables, data) is { } sheet)
                    slots[i] = sheet.Pokemon with { Level = sheet.Level };
            }
            _memory.Read(names + (uint)(boxes.Count * BoxNameSize), name);
            boxes.Add(new PcBox(Gen5Text.Decode(name), slots));
        }
        return boxes;
    }

    /// <remarks>All of the PC is in memory, and only gets to the save file when the player saves.</remarks>
    public BoxMoveResult TryMove(BoxMove move)
    {
        if (Read() is not { PlayerIsFree: true, PartyIsBorrowed: false } || FindParty() is not { } party)
            return BoxMoveResult.Busy;

        uint? from = null;
        if (move.PartyKey is not null)
        {
            if (Find(move.PartyKey) is not { InParty: true } leaving)
                return BoxMoveResult.Gone;
            from = leaving.Address;
        }

        uint boxPlace;
        byte[]? joining = null;
        if (move.BoxedKey is not null)
        {
            if (Find(move.BoxedKey) is not { InParty: false } found)
                return BoxMoveResult.Gone;
            boxPlace = found.Address;
            var boxed = new byte[Gen5Pokemon.BoxSize];
            _memory.Read(boxPlace, boxed);
            if (Gen5Sheet.ToParty(_tables, boxed, move.Hp, _layout.Version) is not { } data)
                return BoxMoveResult.Gone;
            joining = data;
        }
        else
        {
            boxPlace = BoxSlots().Skip(move.Box * SlotsPerBox).Take(SlotsPerBox).FirstOrDefault(IsFree);
            if (boxPlace == 0)
                return BoxMoveResult.BoxFull;
        }

        return party.Move(from, boxPlace, joining);
    }

    private bool IsFree(uint boxPlace)
    {
        Span<byte> data = stackalloc byte[Gen5Pokemon.BoxSize];
        _memory.Read(boxPlace, data);
        return PokemonCipher.IsEmpty(data);
    }

    private DsParty? FindParty() => FindPart(PartyPart) is { } party ? new DsParty(_memory, party, Gen5Pokemon.PartySize) : null;

    public byte[]? ReadAtRest(string key)
    {
        if (Find(key) is not { } found)
            return null;
        var data = new byte[found.InParty ? Gen5Pokemon.PartySize : Gen5Pokemon.BoxSize];
        _memory.Read(found.Address, data);
        var plain = new byte[data.Length];
        return PokemonCipher.IsAtRest(data) && PokemonCipher.TryDecrypt(data, plain) ? plain : null;
    }

    /// <summary>Turns off the offer to switch Pokemon after beating one of a trainer's.</summary>
    internal void UseSetMode()
    {
        if (FindPart(PlayerPart) is not { } player)
            return;
        ushort options = _memory.ReadU16(player);
        if ((options & SetModeOption) != 0)
            return;
        options |= SetModeOption;
        _memory.Write(player, [(byte)options, (byte)(options >> 8)]);
    }

    /// <summary>Takes away any HP the given party members have been healed.</summary>
    internal void KeepFainted(IReadOnlyCollection<string> keys)
    {
        Span<byte> data = stackalloc byte[Gen5Pokemon.PartySize];
        foreach (string key in keys)
        {
            if (Find(key) is not { InParty: true } found)
                continue;
            _memory.Read(found.Address, data);
            if (PokemonCipher.FaintedHp(data) is { } fainted)
                _memory.Write(found.Address + PokemonCipher.HpOffset, [(byte)fainted, (byte)(fainted >> 8)]);
        }
    }

    /// <summary>Tells the current battle that there is no room for another Pokemon, or takes that back.</summary>
    internal void BlockCatching(bool blocked)
    {
        if (FindBattle() is not { } process || Follow(process + ProcessData) is not { } setup)
        {
            _markedBattle = 0;
            return;
        }
        byte flags = _memory.ReadU8(setup + _layout.BattleFlags);
        if (blocked && (flags & NoRoom) == 0)
        {
            _memory.Write(setup + _layout.BattleFlags, [(byte)(flags | NoRoom)]);
            _markedBattle = setup;
        }
        else if (!blocked && _markedBattle == setup)
        {
            // Only when it was not the game's own doing.
            _memory.Write(setup + _layout.BattleFlags, [(byte)(flags & ~NoRoom)]);
            _markedBattle = 0;
        }
    }

    /// <summary>Clears the bag's shortcut to the item used last, if that is not allowed. It is a way around the bag.</summary>
    internal void ForgetLastItem(Func<int, bool> isRefused)
    {
        if (Follow(_layout.GameSystem) is not { } system || Follow(system + PlayerData) is not { } data || Follow(data + LastItems) is not { } items)
            return;
        uint last = items + _layout.LastItem;
        ushort used = _memory.ReadU16(last);
        if (used != 0 && isRefused(used))
            _memory.Write(last, [0, 0, 0, 0]);
    }

    /// <summary>What the DS games put in front of any text they have in memory.</summary>
    private const uint TextMark = 0xB6F8D2EC;

    private const uint ProcessData = 0x10, ProcessWork = 0x14;

    private sealed record Battle(BattleTypes Types, IReadOnlyList<Pokemon> Party, Pokemon? Enemy, Pokemon? OtherEnemy, string? Text);

    /// <summary>The process that runs a battle, from when the game starts to set it up until it has gone.</summary>
    private uint? FindBattle()
    {
        const uint current = 0x08, overlay = 0x04;
        return Follow(_layout.GameSystem) is { } system && Follow(system + Processes) is { } manager && Follow(manager + current) is { } process
            && _memory.ReadU32(process + overlay) == _layout.BattleOverlay ? process : null;
    }

    /// <summary>Returns null until everyone in the battle has been set up.</summary>
    private Battle? ReadBattle(IReadOnlyList<Pokemon> saved, bool nothingYet)
    {
        const int player = 0, opponent = 1;
        const uint wild = 0, trainer = 1;
        if (FindBattle() is not { } process || Follow(process + ProcessData) is not { } setup || Follow(process + ProcessWork) is not { } work
            || Follow(work) != setup || ReadFighters(work, player) is not { Count: > 0 } own || ReadFighters(work, opponent) is not { Count: > 0 } enemies)
            return null;

        uint kind = _memory.ReadU32(setup);
        // Lessons and borrowed teams are fought with Pokemon that are not in the party.
        bool isOwnParty = own.Exists(p => saved.Any(s => s.Key == p.Key));
        BattleTypes types = kind switch
        {
            wild => BattleTypes.None,
            trainer => BattleTypes.Trainer | (nothingYet ? BattleTypes.FirstBattle : 0),
            2 => BattleTypes.BattleTower,
            _ => BattleTypes.Link,
        };
        if (!isOwnParty)
            types |= BattleTypes.OtherExhibition;

        // Switching moves Pokemon around in the battle, so keep to the order of the party.
        bool isExhibition = (types & BattleTypes.Exhibition) != 0;
        IReadOnlyList<Pokemon> party = isExhibition ? saved : [.. saved.Select(s => own.Find(p => p.Key == s.Key) ?? s)];
        return new Battle(types, party, enemies[0], kind == wild && enemies.Count > 1 ? enemies[1] : null, ReadText(work));
    }

    /// <summary>The message being shown, with the names filled in. It is the one long text the battle's main part has.</summary>
    private string? ReadText(uint work)
    {
        const uint mainPart = 4, searched = 0x200, characters = 8;
        int room = _layout.BattleTextRoom;
        if (Follow(work + mainPart) is not { } main)
            return null;
        for (uint offset = 0; offset < searched; offset += 4)
        {
            if (Follow(main + offset) is not { } text || _memory.ReadU16(text) != room || _memory.ReadU32(text + 4) != TextMark)
                continue;
            Span<byte> codes = stackalloc byte[Math.Min((int)_memory.ReadU16(text + 2), room / 2) * 2];
            _memory.Read(text + characters, codes);
            return Gen5Text.Decode(codes);
        }
        return null;
    }

    /// <summary>One side's Pokemon as they are in the battle, with the ones that are out first.</summary>
    private List<Pokemon>? ReadFighters(uint work, int side)
    {
        const uint teams = 0xC8 + 4, teamSize = 0x1C, count = 0x18;
        const uint experienceOffset = 8, speciesOffset = 0x0C, maxHpOffset = 0x0E, hpOffset = 0x10, levelOffset = 0x18, conditionsOffset = 0x20;
        uint team = work + teams + (uint)side * teamSize;
        int members = _memory.ReadU8(team + count);
        if (members > PartySlots)
            return null;
        var fighters = new List<Pokemon>(members);
        Span<byte> data = stackalloc byte[Gen5Pokemon.PartySize], conditions = stackalloc byte[Conditions.BattleSize];
        for (int i = 0; i < members; i++)
        {
            if (Follow(team + (uint)i * 4) is not { } fighter || Follow(fighter) is not { } source)
                return null;
            _memory.Read(source, data);
            int hp = _memory.ReadU16(fighter + hpOffset), maxHp = _memory.ReadU16(fighter + maxHpOffset), level = _memory.ReadU8(fighter + levelOffset);
            if (!Gen5Pokemon.TryDecode(data, out Gen5Pokemon? pokemon) || maxHp == 0 || hp > maxHp || level is 0 or > 100)
                return null;
            // Like the level, this can be ahead of the Pokemon behind it until the battle is over.
            int experience = _memory.ReadU16(fighter + speciesOffset) == pokemon!.Species ? (int)_memory.ReadU32(fighter + experienceOffset) : 0;
            // The Pokemon behind it only hears of a condition now and then.
            _memory.Read(fighter + conditionsOffset, conditions);
            fighters.Add(pokemon with
            {
                Hp = hp, MaxHp = maxHp, Level = level, Experience = Math.Max(experience, pokemon.Experience), Condition = Conditions.FromBattle(conditions),
            });
        }
        return fighters;
    }

    private static BattleOutcome OutcomeOf(uint result) => result switch
    {
        0 => BattleOutcome.Lost,
        1 => BattleOutcome.Won,
        2 => BattleOutcome.Drew,
        3 => BattleOutcome.Ran,
        4 => BattleOutcome.PokemonFled,
        5 => BattleOutcome.Caught,
        _ => BattleOutcome.None,
    };

    private static bool HasBadge(byte badges, int gym) => (badges >> gym & 1) != 0;

    /// <summary>
    /// The game keeps this as a number mixed with one made from the player's save. Until it is chosen there is no
    /// valid number, which counts as normal.
    /// </summary>
    private int ReadDifficulty()
    {
        const uint mixed = 0x50, mixer = 0x5C;
        if (_layout.DifficultyPart is not { } part || FindPart(part) is not { } keys)
            return 0;
        return (_memory.ReadU32(keys + mixed) ^ _memory.ReadU32(keys + mixer)) switch
        {
            0x00031239 => 0,
            0x00049589 => 2,
            _ => 1,
        };
    }

    private List<Pokemon>? ReadParty(uint party)
    {
        uint count = _memory.ReadU32(party + 4);
        if (count > PartySlots)
            return null;
        var members = new List<Pokemon>((int)count);
        for (int slot = 0; slot < count; slot++)
        {
            if (ReadPartyMember(party, slot) is not { } member)
                return null;
            members.Add(member);
        }
        return members;
    }

    private Gen5Pokemon? ReadPartyMember(uint party, int slot)
    {
        if (slot >= Math.Min(_memory.ReadU32(party + 4), PartySlots))
            return null;
        Span<byte> data = stackalloc byte[Gen5Pokemon.PartySize];
        _memory.Read(party + PartyStart + (uint)(slot * Gen5Pokemon.PartySize), data);
        return Gen5Pokemon.TryDecode(data, out Gen5Pokemon? pokemon) ? pokemon : null;
    }

    private (uint Address, bool InParty)? Find(string key)
    {
        if (FindPart(PartyPart) is not { } party)
            return null;
        for (int slot = 0; slot < PartySlots; slot++)
        {
            if (ReadPartyMember(party, slot)?.Key == key)
                return (party + PartyStart + (uint)(slot * Gen5Pokemon.PartySize), true);
        }
        Span<byte> data = stackalloc byte[Gen5Pokemon.BoxSize];
        foreach (uint address in BoxSlots())
        {
            _memory.Read(address, data);
            if (Gen5Pokemon.TryDecode(data, out Gen5Pokemon? pokemon) && pokemon!.Key == key)
                return (address, false);
        }
        return null;
    }

    /// <summary>The address of every place in the PC. Each box is a part of the save by itself.</summary>
    private IEnumerable<uint> BoxSlots() =>
        Enumerable.Range(FirstBox, BoxCount).Select(FindPart).OfType<uint>()
            .SelectMany(box => Enumerable.Range(0, SlotsPerBox).Select(slot => box + (uint)(slot * Gen5Pokemon.BoxSize)));

    private bool HasPokeBalls()
    {
        const int slots = 310, slotSize = 4;
        if (FindPart(BagPart) is not { } bag)
            return false;
        Span<byte> items = stackalloc byte[slots * slotSize];
        _memory.Read(bag, items);
        for (int i = 0; i < items.Length; i += slotSize)
        {
            if (IsPokeBall(BinaryPrimitives.ReadUInt16LittleEndian(items[i..])) && BinaryPrimitives.ReadUInt16LittleEndian(items[(i + 2)..]) != 0)
                return true;
        }
        return false;
    }

    private static bool IsPokeBall(int item) => item is (>= 1 and <= 16) or (>= 492 and <= 500) or 576;

    private bool ReadFlag(uint events, int flag) => (_memory.ReadU8(events + _layout.EventFlags + (uint)flag / 8) >> (flag % 8) & 1) != 0;

    /// <summary>The save in memory has a list of its parts, with where each one starts.</summary>
    private uint? FindPart(int part)
    {
        const uint saved = 0x10, list = 0x2C, contents = 0x34, entries = 0x14, entrySize = 12, offset = 8, largest = 0x80000;
        if (Follow(_layout.GameSystem) is not { } system || Follow(system + PlayerData) is not { } data || Follow(data) is not { } control
            || Follow(control + saved) is not { } save || Follow(save + list) is not { } parts || Follow(save + contents) is not { } start
            || Follow(parts + entries) is not { } first)
            return null;
        uint at = _memory.ReadU32(first + (uint)part * entrySize + offset);
        return at < largest ? start + at : null;
    }

    /// <summary>Follows a pointer, or returns null while it points at nothing.</summary>
    private uint? Follow(uint pointer)
    {
        uint address = _memory.ReadU32(pointer);
        return address is >= NdsRom.ProgramStart and < 0x02400000 ? address : null;
    }
}
