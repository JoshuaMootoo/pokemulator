using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.GameBoy.Gen2;

/// <summary>What the second generation's ROMs say about names, places, encounters and bosses.</summary>
internal sealed class Gen2Tables
{
    public const int SpeciesNameLength = 10;
    private const int SpeciesCount = 252;
    private const int MoveCount = 251;
    private const int ItemCount = 255;
    private const int TypeCount = 28;
    private const int BaseStatsSize = 32;
    private const int LongestName = 20;
    private const byte EndOfList = 0xFF;

    // In the order most players meet them. The badge is the number of its bit, with Kanto's after Johto's.
    private static readonly (int Class, int Badge)[] JohtoGyms = [(0x01, 0), (0x03, 1), (0x02, 2), (0x04, 3), (0x07, 5), (0x06, 4), (0x05, 6), (0x08, 7)];
    private static readonly (int Class, int Badge)[] KantoGyms = [(0x13, 10), (0x23, 13), (0x12, 9), (0x15, 11), (0x1A, 12), (0x11, 8), (0x2E, 14), (0x40, 15)];

    private readonly IGameMemory _memory;
    private readonly Gen2Layout _layout;
    private readonly string[] _moves;
    private readonly string[] _items;

    public Gen2Tables(IGameMemory memory, Gen2Layout layout)
    {
        _memory = memory;
        _layout = layout;
        _moves = memory.ReadNames(layout.MoveNames, MoveCount);
        _items = memory.ReadNames(layout.ItemNames, ItemCount);
        Data = new GameData(LoadSpecies(), LoadAreas(), LoadEvolutions())
        {
            Title = layout.Title,
            RegionName = "Johto",
            ReadFirstType = species => TypeName(memory.ReadU8(BaseStatsOf(species) + 7)),
            BadgeCount = JohtoGyms.Length + KantoGyms.Length,
            Encounters = LoadEncounters(),
            BossesByDifficulty = [LoadBosses()],
        };
    }

    public GameData Data { get; }

    public string MoveName(int move) => move > 0 && move <= _moves.Length ? _moves[move - 1] : $"Unknown ({move})";

    public string MoveDescription(int move) =>
        move is > 0 and <= MoveCount ? _memory.ReadText(_memory.ReadPointer(_layout.MoveDescriptions + (uint)(move - 1) * 2), 48) : "";

    public string ItemName(int item) => item > 0 && item <= _items.Length ? _items[item - 1] : $"Unknown ({item})";

    public string TypeName(int type) =>
        type < TypeCount ? _memory.ReadName(_memory.ReadPointer(_layout.TypeNames + (uint)type * 2), LongestName) : $"Unknown ({type})";

    /// <summary>Where the game keeps a species' base stats and types.</summary>
    public uint BaseStatsOf(int species) => _layout.BaseStats + (uint)((species - 1) * BaseStatsSize);

    /// <summary>The place name shown for a map, or zero for the few that go by the name of wherever you came from.</summary>
    public int AreaOf(int group, int number)
    {
        const int groups = 26, headerSize = 9, place = 5;
        if (group is < 1 or > groups || number < 1)
            return 0;
        int area = _memory.ReadU8(HeaderOf(group, number, headerSize) + place);
        return area < _layout.LandmarkCount ? area : 0;
    }

    /// <summary>The next move a species learns by levelling up.</summary>
    public (int, string)? NextMove(int species, int level)
    {
        (_, uint address) = ReadEvolutions(species);
        const int longestList = 32;
        for (int i = 0; i < longestList && _memory.ReadU8(address) is > 0 and var learnedAt; i++, address += 2)
        {
            if (learnedAt > level)
                return (learnedAt, MoveName(_memory.ReadU8(address + 1)));
        }
        return null;
    }

    /// <summary>Position in the list of bosses of the next one to beat, or null once there are none left.</summary>
    public static int? NextBoss(int badges, bool isChampion, bool beatLastOfEliteFour, bool beatRed)
    {
        const int leagueBosses = 2;
        int kanto = JohtoGyms.Length + leagueBosses;
        int gym = Array.FindIndex(JohtoGyms, g => (badges >> g.Badge & 1) == 0);
        if (gym >= 0)
            return gym;
        if (!isChampion)
            return JohtoGyms.Length + (beatLastOfEliteFour ? 1 : 0);
        gym = Array.FindIndex(KantoGyms, g => (badges >> g.Badge & 1) == 0);
        return gym >= 0 ? kanto + gym : beatRed ? null : kanto + KantoGyms.Length;
    }

    private uint HeaderOf(int group, int number, int headerSize) =>
        _memory.ReadPointer(_layout.MapGroups + (uint)(group - 1) * 2) + (uint)((number - 1) * headerSize);

    private string[] LoadSpecies() =>
        [.. Enumerable.Range(0, SpeciesCount).Select(i => i == 0 ? "" : _memory.ReadName(_layout.SpeciesNames + (uint)((i - 1) * SpeciesNameLength), SpeciesNameLength))];

    private string[] LoadAreas() =>
        [.. Enumerable.Range(0, _layout.LandmarkCount).Select(i => i == 0 ? "" : _memory.ReadName(_memory.ReadPointer(_layout.Landmarks + (uint)i * 4 + 2), LongestName))];

    private List<(int, int)> LoadEvolutions() =>
        [.. Enumerable.Range(1, SpeciesCount - 1).SelectMany(from => ReadEvolutions(from).Targets.Select(to => (from, to)))];

    private (List<int> Targets, uint Moves) ReadEvolutions(int species)
    {
        const int byStats = 5, mostEvolutions = 8;
        var targets = new List<int>();
        uint address = _memory.ReadPointer(_layout.EvolutionsAndMoves + (uint)(species - 1) * 2);
        for (int i = 0; i < mostEvolutions && _memory.ReadU8(address) is > 0 and var method; i++)
        {
            address += method == byStats ? 4u : 3u;
            int target = _memory.ReadU8(address - 1);
            if (target is > 0 and < SpeciesCount)
                targets.Add(target);
        }
        return (targets, address + 1);
    }

    private IReadOnlyList<AreaEncounters> LoadEncounters()
    {
        var areas = new EncounterBuilder(SpeciesCount);
        LoadGrass(areas, _layout.WildPokemon[0], isSwarm: false);
        LoadGrass(areas, _layout.WildPokemon[2], isSwarm: false);
        LoadGrass(areas, _layout.SwarmingPokemon, isSwarm: true);
        LoadWater(areas, _layout.WildPokemon[1]);
        LoadWater(areas, _layout.WildPokemon[3]);
        LoadTrees(areas, _layout.TreeMaps, EncounterMethod.Headbutt);
        LoadTrees(areas, _layout.RockMaps, EncounterMethod.RockSmash);
        LoadContest(areas);

        foreach (Gen2Layout.Special special in _layout.Specials)
            areas.Add(special.Area, new SpecialPokemon(special.Kind, _memory.ReadU8(special.Species), special.Level == 0 ? 0 : _memory.ReadU8(special.Level), special.Note));
        for (int i = 0; i < _layout.TradeAreas.Length; i++)
        {
            const int tradeSize = 32;
            uint trade = _layout.Trades + (uint)(i * tradeSize);
            areas.Add(_layout.TradeAreas[i], new SpecialPokemon(SpecialKind.Trade, _memory.ReadU8(trade + 2), 0) { WantedSpecies = _memory.ReadU8(trade + 1) });
        }
        if (_layout.OddEggs != 0)
        {
            const int oddEggs = 14, oddEggSize = 59;
            foreach (int species in Enumerable.Range(0, oddEggs).Select(i => (int)_memory.ReadU8(_layout.OddEggs + (uint)(i * oddEggSize))).Distinct())
                areas.Add(Gen2Layout.OddEggArea, new SpecialPokemon(SpecialKind.Egg, species, 0, "The Odd Egg holds one of these"));
        }
        return areas.Build();
    }

    private void LoadGrass(EncounterBuilder areas, uint entry, bool isSwarm)
    {
        const int entrySize = 47, firstSlot = 5;
        int[] chances = [30, 30, 20, 10, 5, 4, 1];
        int timeSize = chances.Length * 2;
        foreach (uint map in Entries(entry, entrySize))
        {
            int area = ReadArea(map);
            WildSlot[][] times = [.. Enumerable.Range(0, 3).Select(time => ReadSlots(map + firstSlot + (uint)(time * timeSize), chances))];
            (WildSlot[] morning, WildSlot[] day, WildSlot[] night) = (times[0], times[1], times[2]);
            if (isSwarm)
            {
                areas.AddMap(area, EncounterMethod.WalkingInSwarm, day);
                continue;
            }
            areas.AddMap(area, EncounterMethod.Walking, day);
            if (!morning.SequenceEqual(day))
                areas.AddMap(area, EncounterMethod.WalkingInMorning, morning);
            if (!night.SequenceEqual(day))
                areas.AddMap(area, EncounterMethod.WalkingAtNight, night);
        }
    }

    /// <summary>Fishing is listed wherever there is water to surf on, since every map has fish set for it, even indoors.</summary>
    private void LoadWater(EncounterBuilder areas, uint entry)
    {
        const int entrySize = 9, firstSlot = 3, headerSize = 9, fishInHeader = 8, fishGroups = 13, fishGroupSize = 7;
        int[] chances = [60, 30, 10];
        EncounterMethod[] rods = [EncounterMethod.OldRod, EncounterMethod.GoodRod, EncounterMethod.SuperRod];
        foreach (uint map in Entries(entry, entrySize))
        {
            int area = ReadArea(map);
            areas.AddMap(area, EncounterMethod.Surfing, ReadSlots(map + firstSlot, chances));
            int group = _memory.ReadU8(HeaderOf(_memory.ReadU8(map), _memory.ReadU8(map + 1), headerSize) + fishInHeader);
            if (group is < 1 or > fishGroups)
                continue;
            for (int rod = 0; rod < rods.Length; rod++)
                areas.AddMap(area, rods[rod], ReadFish(_memory.ReadPointer(_layout.FishGroups + (uint)((group - 1) * fishGroupSize + 1 + rod * 2))));
        }
    }

    private List<WildSlot> ReadFish(uint address)
    {
        const int longestList = 8;
        var slots = new List<WildSlot>();
        int before = 0;
        for (int i = 0; i < longestList; i++, address += 3)
        {
            // Each chance includes those before it, out of 255.
            int soFar = _memory.ReadU8(address), species = _memory.ReadU8(address + 1), level = _memory.ReadU8(address + 2);
            int chance = (int)Math.Round(soFar / 2.55) - (int)Math.Round(before / 2.55);
            if (species == 0)
            {
                // The level stands for a pair of fish instead, one by day and one by night.
                uint pair = _layout.TimeFishGroups + (uint)level * 4;
                WildSlot byDay = SpeciesThenLevel(pair, chance), byNight = SpeciesThenLevel(pair + 2, chance);
                slots.Add(byDay);
                if (byNight != byDay)
                    slots.Add(byNight);
            }
            else
            {
                slots.Add(new WildSlot(species, level, level, chance));
            }
            before = soFar;
            if (soFar == byte.MaxValue)
                break;
        }
        return slots;
    }

    /// <summary>Headbutted trees and smashed rocks. Trees have a second list, for the rare ones among them.</summary>
    private void LoadTrees(EncounterBuilder areas, uint entry, EncounterMethod method)
    {
        const int entrySize = 3;
        foreach (uint map in Entries(entry, entrySize))
        {
            int set = _memory.ReadU8(map + 2);
            if (set < 1 || set >= _layout.UsedTreeSets)
                continue;
            uint address = _memory.ReadPointer(_layout.TreeSets + (uint)set * 2);
            int lists = method == EncounterMethod.Headbutt ? 2 : 1;
            for (int list = 0; list < lists; list++)
            {
                var slots = new List<WildSlot>();
                foreach (uint slot in Entries(address, entrySize))
                    slots.Add(SpeciesThenLevel(slot + 1, _memory.ReadU8(slot)));
                areas.AddMap(ReadArea(map), method, slots);
                address += (uint)(slots.Count * entrySize) + 1;
            }
        }
    }

    private void LoadContest(EncounterBuilder areas)
    {
        const int entrySize = 4, nationalPark = 0x13;
        areas.AddMap(nationalPark, EncounterMethod.BugContest, Entries(_layout.ContestPokemon, entrySize).Select(slot =>
            new WildSlot(_memory.ReadU8(slot + 1), _memory.ReadU8(slot + 2), _memory.ReadU8(slot + 3), _memory.ReadU8(slot))));
    }

    /// <summary>The address of each entry in a table that ends with 0xFF.</summary>
    private IEnumerable<uint> Entries(uint address, int size)
    {
        const int longestTable = 256;
        for (int i = 0; i < longestTable && _memory.ReadU8(address) != EndOfList; i++, address += (uint)size)
            yield return address;
    }

    private int ReadArea(uint map) => AreaOf(_memory.ReadU8(map), _memory.ReadU8(map + 1));

    private WildSlot[] ReadSlots(uint address, int[] chances) => [.. chances.Select((chance, i) =>
    {
        int level = _memory.ReadU8(address + (uint)i * 2);
        return new WildSlot(_memory.ReadU8(address + (uint)i * 2 + 1), level, level, chance);
    })];

    private WildSlot SpeciesThenLevel(uint address, int chance)
    {
        int level = _memory.ReadU8(address + 1);
        return new WildSlot(_memory.ReadU8(address), level, level, chance);
    }

    /// <summary>
    /// The gym leaders of both regions, the last of the Elite Four, the Champion and Red, with the level of the strongest
    /// Pokemon each has. The cap never goes back down, even where a later leader is weaker than an earlier one.
    /// </summary>
    private List<Boss> LoadBosses()
    {
        const int karen = 0x0E, champion = 0x10, red = 0x3F;
        var bosses = new List<Boss>();
        foreach (int trainer in JohtoGyms.Select(g => g.Class).Concat([karen, champion]).Concat(KantoGyms.Select(g => g.Class)).Append(red))
        {
            Boss boss = ReadBoss(trainer);
            bosses.Add(boss with { TopLevel = Math.Max(boss.TopLevel, bosses.LastOrDefault()?.TopLevel ?? 0) });
        }
        return bosses;
    }

    private Boss ReadBoss(int trainerClass)
    {
        const int hasMoves = 1, hasItems = 2, longestTeam = 6;
        uint address = _memory.ReadPointer(_layout.Trainers + (uint)(trainerClass - 1) * 2);
        string name = _memory.ReadName(address, LongestName);
        address = _memory.SkipPast(address, GameBoyText.Terminator);
        int kind = _memory.ReadU8(address++), size = 2 + ((kind & hasMoves) != 0 ? 4 : 0) + ((kind & hasItems) != 0 ? 1 : 0);
        int top = Entries(address, size).Take(longestTeam).Select(pokemon => (int)_memory.ReadU8(pokemon)).DefaultIfEmpty().Max();
        return new Boss(name, top is > 0 and <= Formulas.MaxLevel ? top : Formulas.MaxLevel);
    }
}
