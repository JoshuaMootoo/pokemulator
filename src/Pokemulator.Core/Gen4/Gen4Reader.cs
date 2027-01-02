using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen4;

/// <summary>Reads game state out of a running Gen 4 game.</summary>
internal sealed class Gen4Reader : IGameReader
{
    private const int PartySlots = DsParty.Slots, SlotsPerBox = 30, BoxNameSize = 40;
    private const uint PartyStart = 8;

    // Within the save.
    private const uint FullSaveNeeded = 0x0C;

    // Within the player's part of the save.
    private const uint PlayerName = 4, PlayerTrainerId = 0x14, PlayerBadges = 0x1E;
    private const int PlayerNameSize = 16;
    private const ushort SetModeOption = 1 << 6;

    private readonly IGameMemory _memory;
    private readonly Gen4Layout _layout;
    private readonly Gen4Tables _tables;
    private BattleOutcome _outcome;

    private Gen4Reader(IGameMemory memory, Gen4Layout layout, NdsRom rom)
    {
        _memory = memory;
        _layout = layout;
        Program = rom.ReadProgram();
        _tables = new Gen4Tables(rom, layout, Program);
    }

    public GameData Data => _tables.Data;

    /// <summary>The main program as the game loads it.</summary>
    internal byte[] Program { get; }

    /// <summary>Returns null when the loaded game is not one the tracker understands.</summary>
    public static Gen4Reader? TryCreate(IGameMemory memory, NdsRom rom) =>
        Gen4Layout.For(rom) is { } layout ? new Gen4Reader(memory, layout, rom) : null;

    internal Gen4Layout Layout => _layout;

    /// <summary>Returns null while no save is loaded, a battle is starting or ending, or the game is part way through updating its data.</summary>
    public GameSnapshot? Read()
    {
        if (Follow(_layout.SaveData) is not { } save || Follow(_layout.FieldSystem) is not { } field
            || FindPart(save, _layout.PlayerPart) is not { } player || FindPart(save, _layout.FlagsPart) is not { } flags)
            return null;

        uint trainerId = _memory.ReadU32(player + PlayerTrainerId);
        if (trainerId == 0 || Follow(field + _layout.Location) is not { } here || _tables.AreaOf(_memory.ReadU16(here)) is not { } area)
            return null;

        const uint processes = 0, mapProcess = 0, openApplication = 4, currentTask = 0x10;
        if (Follow(field + processes) is not { } manager)
            return null;
        uint? application = Follow(manager + openApplication);
        bool inBattle = application is { } app && _memory.ReadU32(app) == _memory.ReadU32(_layout.BattleApplication);
        bool inOverworld = application is null && Follow(manager + mapProcess) is not null && _memory.ReadU32(field + _layout.RunningMap) != 0;

        Battle? battle = null;
        if (inBattle)
        {
            battle = ReadBattle(application!.Value);
            if (battle is null)
                return null;
            _outcome = battle.Outcome;
        }

        // Battles that lend Pokemon, or put them back as they were, keep the player's own in the save.
        bool isExhibition = battle is not null && (battle.Types & BattleTypes.Exhibition) != 0;
        uint? partyAddress = battle is not null && !isExhibition ? battle.Party : FindPart(save, _layout.PartyPart);
        if (partyAddress is not { } party || ReadParty(party) is not { } members)
            return null;

        Span<byte> name = stackalloc byte[PlayerNameSize];
        _memory.Read(player + PlayerName, name);
        byte badges = _memory.ReadU8(player + PlayerBadges);
        byte moreBadges = _layout.SecondRegion is { } second ? _memory.ReadU8(player + second.Badges) : (byte)0;
        return new GameSnapshot
        {
            TrainerId = trainerId,
            PlayerName = Gen4Text.Decode(name),
            Area = area,
            InOverworld = inOverworld,
            PlayerIsFree = inOverworld && _memory.ReadU32(field + currentTask) == 0,
            InBattle = inBattle,
            BattleTypes = battle?.Types ?? BattleTypes.None,
            BattleOutcome = _outcome,
            BattleText = battle?.Text,
            Party = members,
            Enemy = battle?.Enemy,
            OtherEnemy = battle?.OtherEnemy,
            Badges = _layout.Gyms.Count(g => HasBadge(badges, g)) + (_layout.SecondRegion?.Gyms.Count(g => HasBadge(moreBadges, g)) ?? 0),
            NextBoss = NextBoss(flags, badges, moreBadges),
            HasPokeBalls = FindPart(save, _layout.BagPart) is { } bag && HasPokeBalls(bag),
        };
    }

    public IReadOnlyList<Pokemon> ReadBoxes()
    {
        var boxed = new List<Pokemon>();
        Span<byte> data = stackalloc byte[Gen4Pokemon.BoxSize];
        foreach (uint address in BoxSlots())
        {
            _memory.Read(address, data);
            if (Gen4Pokemon.TryDecode(data, out Gen4Pokemon? pokemon))
                boxed.Add(pokemon! with { ShinyValues = _tables.ShinyValues });
        }
        return boxed;
    }

    public PokemonSheet? ReadSheet(string key)
    {
        if (Find(key) is not { } found)
            return null;
        var data = new byte[found.InParty ? Gen4Pokemon.PartySize : Gen4Pokemon.BoxSize];
        _memory.Read(found.Address, data);
        return Gen4Sheet.Read(_tables, data);
    }

    public (int Reached, int Next)? ExperienceAround(int species, int level) => Gen4Sheet.ExperienceAround(_tables, species, level);

    public bool CanEncode(string name) => Gen4Text.CanEncode(name);

    public bool TryRename(string key, string name)
    {
        if (name.Length > Pokemon.NicknameLength || !CanEncode(name) || Read() is not { PlayerIsFree: true } || Find(key) is not { } found)
            return false;
        Span<byte> data = stackalloc byte[Gen4Pokemon.BoxSize];
        _memory.Read(found.Address, data);
        if (!Gen4Pokemon.TryDecode(data, out Gen4Pokemon? pokemon) || pokemon!.IsEgg)
            return false;

        bool nicknamed = !string.IsNullOrWhiteSpace(name);
        if (!Gen4Pokemon.TryRename(data, Gen4Text.Encode(nicknamed ? name : _tables.RawSpeciesNames[pokemon.Species]), nicknamed))
            return false;
        _memory.Write(found.Address, data);
        if (!found.InParty)
            SaveBoxOf(found.Address);
        return true;
    }

    /// <summary>Has the game's next save include a box that was changed. It would otherwise leave the PC out to save time.</summary>
    private void SaveBoxOf(uint address)
    {
        if (Follow(_layout.SaveData) is not { } save || FindPart(save, _layout.BoxesPart) is not { } boxes)
            return;
        if (_layout.ChangedBoxes is not { } changed)
        {
            _memory.Write(save + FullSaveNeeded, [1, 0, 0, 0]);
            return;
        }
        int box = (int)(address - boxes - _layout.FirstBox) / _layout.BoxSize;
        uint flags = _memory.ReadU32(boxes + changed) | 1u << box;
        _memory.Write(boxes + changed, BitConverter.GetBytes(flags));
    }

    public bool TrySwapParty(string firstKey, string secondKey)
    {
        if (Read() is not { PlayerIsFree: true } || Find(firstKey) is not { InParty: true } first || Find(secondKey) is not { InParty: true } second)
            return false;
        return FindParty() is { } party && party.TrySwap(first.Address, second.Address);
    }

    public IReadOnlyList<PcBox> ReadStorage()
    {
        if (Follow(_layout.SaveData) is not { } save || FindPart(save, _layout.BoxesPart) is not { } pc)
            return [];
        uint names = pc + _layout.BoxNames;
        var boxes = new List<PcBox>();
        Span<byte> name = stackalloc byte[BoxNameSize];
        var data = new byte[Gen4Pokemon.BoxSize];
        foreach (uint[] places in BoxSlots().Chunk(SlotsPerBox).Take(_layout.BoxCount))
        {
            var slots = new Pokemon?[places.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                _memory.Read(places[i], data);
                if (Gen4Sheet.Read(_tables, data) is { } sheet)
                    slots[i] = sheet.Pokemon with { Level = sheet.Level };
            }
            _memory.Read(names + (uint)(boxes.Count * BoxNameSize), name);
            boxes.Add(new PcBox(Gen4Text.Decode(name), slots));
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
            var boxed = new byte[Gen4Pokemon.BoxSize];
            _memory.Read(boxPlace, boxed);
            if (Gen4Sheet.ToParty(_tables, boxed, move.Hp, _layout.Version) is not { } data)
                return BoxMoveResult.Gone;
            joining = data;
        }
        else
        {
            boxPlace = BoxSlots().Skip(move.Box * SlotsPerBox).Take(SlotsPerBox).FirstOrDefault(IsFree);
            if (boxPlace == 0)
                return BoxMoveResult.BoxFull;
        }

        BoxMoveResult result = party.Move(from, boxPlace, joining);
        if (result == BoxMoveResult.Done)
            SaveBoxOf(boxPlace);
        return result;
    }

    private bool IsFree(uint boxPlace)
    {
        Span<byte> data = stackalloc byte[Gen4Pokemon.BoxSize];
        _memory.Read(boxPlace, data);
        return PokemonCipher.IsEmpty(data);
    }

    private DsParty? FindParty() => Follow(_layout.SaveData) is { } save && FindPart(save, _layout.PartyPart) is { } party
        ? new DsParty(_memory, party, Gen4Pokemon.PartySize, _layout.PartyExtraSize) : null;

    public byte[]? ReadAtRest(string key)
    {
        if (Find(key) is not { } found)
            return null;
        var data = new byte[found.InParty ? Gen4Pokemon.PartySize : Gen4Pokemon.BoxSize];
        _memory.Read(found.Address, data);
        var plain = new byte[data.Length];
        return PokemonCipher.IsAtRest(data) && PokemonCipher.TryDecrypt(data, plain) ? plain : null;
    }

    /// <summary>Turns off the offer to switch Pokemon after beating one of a trainer's.</summary>
    internal void UseSetMode()
    {
        if (Follow(_layout.SaveData) is not { } save || FindPart(save, _layout.PlayerPart) is not { } player)
            return;
        ushort options = _memory.ReadU16(player);
        if ((options & SetModeOption) != 0)
            return;
        options |= SetModeOption;
        _memory.Write(player, [(byte)options, (byte)(options >> 8)]);
    }

    /// <summary>Takes away any HP the given party members have been healed.</summary>
    /// <param name="inBattle">A battle has a party of its own, and those who are out are left alone.</param>
    internal void KeepFainted(IReadOnlyCollection<string> keys, bool inBattle)
    {
        if (keys.Count == 0)
            return;
        Battle? battle = inBattle && OpenApplication() is { } application ? ReadBattle(application) : null;
        if (inBattle && (battle is null || (battle.Types & BattleTypes.Exhibition) != 0))
            return;
        if (battle?.Party is not { } party)
        {
            if (Follow(_layout.SaveData) is not { } save || FindPart(save, _layout.PartyPart) is not { } own)
                return;
            party = own;
        }

        Span<byte> data = stackalloc byte[Gen4Pokemon.PartySize];
        for (int slot = 0; slot < PartySlots; slot++)
        {
            if (battle?.SlotsOut.Contains(slot) == true || ReadPartyMember(party, slot) is not { } member || !keys.Contains(member.Key))
                continue;
            uint address = party + PartyStart + (uint)(slot * Gen4Pokemon.PartySize);
            _memory.Read(address, data);
            if (PokemonCipher.FaintedHp(data) is { } fainted)
                _memory.Write(address + PokemonCipher.HpOffset, [(byte)fainted, (byte)(fainted >> 8)]);
        }
    }

    /// <summary>Clears the bag's shortcut to the item used last, if that is not allowed. It is a way around the bag.</summary>
    internal void ForgetLastItem(BattlePockets allowed)
    {
        const uint system = 0x1C, bagOffset = 0x5C, lastItem = 0x1E, lastPocket = 0x20;
        if (OpenApplication() is not { } application || ReadBattle(application) is null
            || Follow(application + system) is not { } battle || Follow(battle + bagOffset) is not { } bag)
            return;
        // These are the four buttons of the bag.
        BattlePockets pocket = _memory.ReadU16(bag + lastPocket) switch
        {
            2 => BattlePockets.PokeBalls,
            3 => BattlePockets.Boosters,
            _ => BattlePockets.Healing,
        };
        if (_memory.ReadU16(bag + lastItem) != 0 && (pocket & allowed) == 0)
            _memory.Write(bag + lastItem, [0, 0, 0, 0]);
    }

    /// <summary>What is open on top of the map, such as a battle.</summary>
    private uint? OpenApplication() =>
        Follow(_layout.FieldSystem) is { } field && Follow(field) is { } manager ? Follow(manager + 4) : null;

    /// <param name="SlotsOut">Places in the party of the player's Pokemon that are out.</param>
    private sealed record Battle(BattleTypes Types, BattleOutcome Outcome, uint Party, IReadOnlyList<int> SlotsOut, Pokemon? Enemy, Pokemon? OtherEnemy, string? Text);

    /// <summary>Returns null unless the battle itself is running, because the game sets it up and clears it away in steps.</summary>
    private Battle? ReadBattle(uint application)
    {
        const uint runState = 0x10, step = 0x14, request = 0x18, system = 0x1C;
        const uint running = 2, fighting = 9;
        if (_memory.ReadU32(application + runState) != running || _memory.ReadU32(application + step) != fighting
            || Follow(application + request) is not { } asked || Follow(application + system) is not { } battle)
            return null;

        const uint types = 0x2C, context = 0x30, fighters = 0x44, parties = 0x68;
        uint kind = _memory.ReadU32(battle + types);
        if (kind != _memory.ReadU32(asked) || _memory.ReadU32(battle + fighters) is not (2 or 4)
            || Follow(battle + parties) is not { } party || Follow(battle + parties + 4) is not { } enemies)
            return null;

        const uint selectedSlots = 0x219C;
        uint? details = Follow(battle + context);
        int SlotOf(uint fighter) => details is { } found ? _memory.ReadU8(found + selectedSlots + fighter) : 0;
        int slot = SlotOf(1);
        Pokemon? enemy = ReadPartyMember(enemies, slot) ?? ReadPartyMember(enemies, 0);

        const uint twoOut = 2, twoTeams = 8, partner = 0x40, trainer = 1;
        bool hasTwoOut = (kind & twoOut) != 0 && (kind & (twoTeams | partner)) == 0;
        int[] slotsOut = hasTwoOut ? [SlotOf(0), SlotOf(2)] : [SlotOf(0)];
        bool hasSecondTeam = (kind & (twoTeams | partner)) != 0 && (kind & trainer) == 0;
        Pokemon? other = hasSecondTeam && Follow(battle + parties + 12) is { } more ? ReadPartyMember(more, 0) : null;

        bool isFirst = (_memory.ReadU32(battle + _layout.BattleStatus) & 1) != 0;
        return new Battle(TypesOf(kind, isFirst), OutcomeOf(_memory.ReadU8(battle + _layout.BattleResult)), party, slotsOut, enemy, other, ReadText(battle));
    }

    /// <summary>The message being shown, with the names filled in.</summary>
    private string? ReadText(uint battle)
    {
        const uint message = 0x18, lengthOffset = 2, characters = 8, textMark = 0xB6F8D2EC;
        const int longest = 160;
        if (Follow(battle + message) is not { } text || _memory.ReadU32(text + 4) != textMark)
            return null;
        Span<byte> codes = stackalloc byte[Math.Min((int)_memory.ReadU16(text + lengthOffset), longest) * 2];
        _memory.Read(text + characters, codes);
        return Gen4Text.Decode(codes);
    }

    private static BattleTypes TypesOf(uint kind, bool isFirst) =>
        ((kind & 0x001) != 0 ? BattleTypes.Trainer : 0)
        | ((kind & 0x004) != 0 ? BattleTypes.Link : 0)
        | ((kind & 0x020) != 0 ? BattleTypes.Safari : 0)
        | ((kind & 0x080) != 0 ? BattleTypes.BattleTower : 0)
        | ((kind & 0x200) != 0 ? BattleTypes.OtherExhibition : 0) // Pal Park.
        | ((kind & 0x400) != 0 ? BattleTypes.WallyTutorial : 0) // The lesson in catching.
        | ((kind & 0x1000) != 0 ? BattleTypes.Safari : 0) // The Bug-Catching Contest, which lends its own balls too.
        | ((kind & 0x2000) != 0 ? BattleTypes.OtherExhibition : 0) // The Trainer House.
        // The story goes on after losing a few battles, such as the first against the rival in Johto.
        | (isFirst || (kind & 0x800) != 0 ? BattleTypes.FirstBattle : 0);

    private static BattleOutcome OutcomeOf(byte result) => (result & 0x3F) switch
    {
        1 => BattleOutcome.Won,
        2 => BattleOutcome.Lost,
        3 => BattleOutcome.Drew,
        4 => BattleOutcome.Caught,
        5 => BattleOutcome.Ran,
        6 => BattleOutcome.PokemonFled,
        _ => BattleOutcome.None,
    };

    /// <summary>Position in the list of bosses of the next one to beat, or null once there are none left.</summary>
    private int? NextBoss(uint flags, byte badges, byte moreBadges)
    {
        const int leagueBosses = 2;
        for (int gym = 0; gym < _layout.Gyms.Count; gym++)
        {
            if (!HasBadge(badges, _layout.Gyms[gym]))
                return gym;
        }
        if (!ReadFlag(flags, _layout.GameCompletedFlag))
            return _layout.Gyms.Count + (ReadFlag(flags, _layout.LeagueStartedFlag) ? 1 : 0);
        if (_layout.SecondRegion is not { } second)
            return null;
        int start = _layout.Gyms.Count + leagueBosses;
        for (int gym = 0; gym < second.Gyms.Count; gym++)
        {
            if (!HasBadge(moreBadges, second.Gyms[gym]))
                return start + gym;
        }
        return _memory.ReadU16(flags + (uint)second.BeatLastTrainer * 2) == 0 ? start + second.Gyms.Count : null;
    }

    private static bool HasBadge(byte badges, BossTrainer gym) => (badges >> gym.BadgeBit!.Value & 1) != 0;

    private List<Pokemon>? ReadParty(uint party)
    {
        int count = _memory.ReadU8(party + 4);
        if (count > PartySlots)
            return null;
        var members = new List<Pokemon>(count);
        for (int slot = 0; slot < count; slot++)
        {
            if (ReadPartyMember(party, slot) is not { } member)
                return null;
            members.Add(member);
        }
        return members;
    }

    private Gen4Pokemon? ReadPartyMember(uint party, int slot)
    {
        if (slot >= Math.Min((int)_memory.ReadU8(party + 4), PartySlots))
            return null;
        Span<byte> data = stackalloc byte[Gen4Pokemon.PartySize];
        _memory.Read(party + PartyStart + (uint)(slot * Gen4Pokemon.PartySize), data);
        return Gen4Pokemon.TryDecode(data, out Gen4Pokemon? pokemon) ? pokemon! with { ShinyValues = _tables.ShinyValues } : null;
    }

    private (uint Address, bool InParty)? Find(string key)
    {
        if (Follow(_layout.SaveData) is not { } save || FindPart(save, _layout.PartyPart) is not { } party)
            return null;
        for (int slot = 0; slot < PartySlots; slot++)
        {
            if (ReadPartyMember(party, slot)?.Key == key)
                return (party + PartyStart + (uint)(slot * Gen4Pokemon.PartySize), true);
        }
        Span<byte> data = stackalloc byte[Gen4Pokemon.BoxSize];
        foreach (uint address in BoxSlots())
        {
            _memory.Read(address, data);
            if (Gen4Pokemon.TryDecode(data, out Gen4Pokemon? pokemon) && pokemon!.Key == key)
                return (address, false);
        }
        return null;
    }

    /// <summary>The address of every place in the PC.</summary>
    private IEnumerable<uint> BoxSlots()
    {
        return Follow(_layout.SaveData) is { } save && FindPart(save, _layout.BoxesPart) is { } boxes
            ? Enumerable.Range(0, _layout.BoxCount * SlotsPerBox).Select(i =>
                boxes + _layout.FirstBox + (uint)(i / SlotsPerBox * _layout.BoxSize + i % SlotsPerBox * Gen4Pokemon.BoxSize)) : [];
    }

    private bool HasPokeBalls(uint bag)
    {
        for (int slot = 0; slot < _layout.PokeBallsPocketSlots; slot++)
        {
            uint address = bag + (uint)(_layout.PokeBallsPocket + slot * 4);
            if (_memory.ReadU16(address) != 0 && _memory.ReadU16(address + 2) != 0)
                return true;
        }
        return false;
    }

    private bool ReadFlag(uint flags, int flag) =>
        (_memory.ReadU8(flags + (uint)(_layout.VariableCount * 2 + flag / 8)) >> (flag % 8) & 1) != 0;

    /// <summary>The save starts with a list of its parts and where each one is.</summary>
    private uint? FindPart(uint save, int part)
    {
        Span<byte> entry = stackalloc byte[16];
        _memory.Read(save + _layout.SaveParts + (uint)(part * entry.Length), entry);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]), offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
        return BinaryPrimitives.ReadInt32LittleEndian(entry) == part && size > 0 && size < _layout.SaveBodySize && offset < _layout.SaveBodySize
            ? save + _layout.SaveBody + offset : null;
    }

    /// <summary>Follows a pointer, or returns null while it points at nothing.</summary>
    private uint? Follow(uint pointer)
    {
        uint address = _memory.ReadU32(pointer);
        return address is >= NdsRom.ProgramStart and < 0x02400000 ? address : null;
    }
}
