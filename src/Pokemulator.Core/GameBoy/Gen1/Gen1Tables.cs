using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.GameBoy.Gen1;

/// <summary>What the first generation's ROMs say about names, places, encounters and bosses.</summary>
internal sealed class Gen1Tables
{
    public const int SpeciesNameLength = 10;
    private const int SpeciesCount = 191; // Numbered in the order the game's makers added them, with gaps, from 1.
    private const int MoveCount = 165;
    private const int TypeCount = 27;
    private const int MapCount = 248;
    private const int FirstIndoorMap = 37;
    private const int BaseStatsSize = 28;
    private const int MewNumber = 151;

    private readonly IGameMemory _memory;
    private readonly Gen1Layout _layout;
    private readonly int[] _areaOfMap = new int[MapCount];
    private readonly string[] _moves;

    public Gen1Tables(IGameMemory memory, Gen1Layout layout)
    {
        _memory = memory;
        _layout = layout;
        _moves = memory.ReadNames(layout.MoveNames, MoveCount);
        string[] areas = LoadAreas();
        Data = new GameData(LoadSpecies(), areas, LoadEvolutions())
        {
            Title = layout.Title,
            RegionName = "Kanto",
            ReadFirstType = species => TypeName(memory.ReadU8(BaseStatsOf(species) + 6)),
            Encounters = LoadEncounters(),
            BossesByDifficulty = [LoadBosses()],
        };
    }

    public GameData Data { get; }

    /// <summary>Maps with the same name on the Town Map count as one area, known by the lowest of their numbers.</summary>
    public int AreaOf(int map) => (uint)map < _areaOfMap.Length ? _areaOfMap[map] : map;

    public string MoveName(int move) => move > 0 && move <= _moves.Length ? _moves[move - 1] : $"Unknown ({move})";

    public string TypeName(int type) =>
        type < TypeCount ? _memory.ReadName(_memory.ReadPointer(_layout.TypeNames + (uint)type * 2), 10) : $"Unknown ({type})";

    /// <summary>Where the game keeps a species' base stats and types.</summary>
    public uint BaseStatsOf(int species)
    {
        int number = _memory.ReadU8(_layout.PokedexOrder + (uint)species - 1);
        return number == MewNumber && _layout.MewBaseStats != 0 ? _layout.MewBaseStats
            : _layout.BaseStats + (uint)(Math.Max(number, 1) - 1) * BaseStatsSize;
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

    private string[] LoadSpecies() =>
        [.. Enumerable.Range(0, SpeciesCount).Select(i => i == 0 ? "" : _memory.ReadName(_layout.SpeciesNames + (uint)((i - 1) * SpeciesNameLength), SpeciesNameLength))];

    private string[] LoadAreas()
    {
        var names = new string[MapCount];
        Array.Fill(names, "");
        var areas = new Dictionary<uint, int>();
        for (int map = 0; map < MapCount; map++)
        {
            uint name = NameOfMap(map);
            if (areas.TryAdd(name, map))
                names[map] = _memory.ReadName(name, 20);
            _areaOfMap[map] = areas[name];
        }
        return names;
    }

    private uint NameOfMap(int map)
    {
        if (map < FirstIndoorMap)
            return _memory.ReadPointer(_layout.OutdoorMaps + (uint)map * 3 + 1);
        // Each entry covers every map up to the number it starts with.
        uint entry = _layout.IndoorMaps;
        for (int i = 0; i < MapCount && _memory.ReadU8(entry) <= map; i++)
            entry += 4;
        return _memory.ReadPointer(entry + 2);
    }

    private List<(int, int)> LoadEvolutions() =>
        [.. Enumerable.Range(1, SpeciesCount - 1).SelectMany(from => ReadEvolutions(from).Targets.Select(to => (from, to)))];

    private (List<int> Targets, uint Moves) ReadEvolutions(int species)
    {
        const int byItem = 2, mostEvolutions = 8;
        var targets = new List<int>();
        uint address = _memory.ReadPointer(_layout.EvolutionsAndMoves + (uint)(species - 1) * 2);
        for (int i = 0; i < mostEvolutions && _memory.ReadU8(address) is > 0 and var method; i++)
        {
            address += method == byItem ? 4u : 3u;
            int target = _memory.ReadU8(address - 1);
            if (target is > 0 and < SpeciesCount)
                targets.Add(target);
        }
        return (targets, address + 1);
    }

    private IReadOnlyList<AreaEncounters> LoadEncounters()
    {
        int[] chances = [20, 20, 15, 10, 10, 10, 5, 5, 4, 1];
        var areas = new EncounterBuilder(SpeciesCount);
        for (int map = 0; map < MapCount; map++)
        {
            uint table = _memory.ReadPointer(_layout.WildPokemon + (uint)map * 2);
            foreach (EncounterMethod method in new[] { EncounterMethod.Walking, EncounterMethod.Surfing })
            {
                if (_memory.ReadU8(table++) == 0) // How often anything appears.
                    continue;
                uint slots = table;
                areas.AddMap(AreaOf(map), method, chances.Select((chance, i) => LevelThenSpecies(slots + (uint)i * 2, chance)));
                table += (uint)chances.Length * 2;
            }
        }
        LoadFishing(areas);

        foreach (Gen1Layout.Special special in _layout.Specials)
            areas.Add(AreaOf(special.Map), new SpecialPokemon(special.Kind, _memory.ReadU8(special.Species), special.ReadLevel(_memory), special.Note));
        for (int i = 0; i < _layout.TradeMaps.Length; i++)
        {
            const int tradeSize = 14;
            uint trade = _layout.Trades + (uint)(i * tradeSize);
            if (_layout.TradeMaps[i] >= 0)
                areas.Add(AreaOf(_layout.TradeMaps[i]), new SpecialPokemon(SpecialKind.Trade, _memory.ReadU8(trade + 1), 0) { WantedSpecies = _memory.ReadU8(trade) });
        }
        return areas.Build();
    }

    /// <summary>The Old and Good Rods catch the same things everywhere, so they are listed wherever the Super Rod works.</summary>
    private void LoadFishing(EncounterBuilder areas)
    {
        const int mostMaps = 64, endOfList = 0xFF;
        int[] yellowChances = [40, 30, 20, 10];
        // The Old Rod's Pokemon is part of an instruction, with the species before the level.
        WildSlot[] oldRod = [new(_memory.ReadU8(_layout.OldRod + 1), _memory.ReadU8(_layout.OldRod + 2), _memory.ReadU8(_layout.OldRod + 2), 100)];
        WildSlot[] goodRod = [LevelThenSpecies(_layout.GoodRod, 50), LevelThenSpecies(_layout.GoodRod + 2, 50)];
        uint entry = _layout.SuperRod;
        for (int i = 0; i < mostMaps && _memory.ReadU8(entry) is var map && map != endOfList; i++)
        {
            int area = AreaOf(map);
            areas.AddMap(area, EncounterMethod.OldRod, oldRod);
            areas.AddMap(area, EncounterMethod.GoodRod, goodRod);
            if (_layout.SuperRodIsInline)
            {
                uint slots = entry + 1;
                areas.AddMap(area, EncounterMethod.SuperRod, yellowChances.Select((chance, slot) =>
                {
                    int level = _memory.ReadU8(slots + (uint)slot * 2 + 1);
                    return new WildSlot(_memory.ReadU8(slots + (uint)slot * 2), level, level, chance);
                }));
                entry += 9;
            }
            else
            {
                uint group = _memory.ReadPointer(entry + 1);
                int count = Math.Clamp((int)_memory.ReadU8(group), 1, 4);
                areas.AddMap(area, EncounterMethod.SuperRod, Enumerable.Range(0, count).Select(slot => LevelThenSpecies(group + 1 + (uint)slot * 2, 100 / count)));
                entry += 3;
            }
        }
    }

    private WildSlot LevelThenSpecies(uint address, int chance)
    {
        int level = _memory.ReadU8(address);
        return new WildSlot(_memory.ReadU8(address + 1), level, level, chance);
    }

    /// <summary>The gym leaders, Lance and the Champion, with the level of the strongest Pokemon each has.</summary>
    private List<Boss> LoadBosses()
    {
        const int brock = 0x22, misty = 0x23, surge = 0x24, erika = 0x25, koga = 0x26, blaine = 0x27, sabrina = 0x28, giovanni = 0x1D,
            lance = 0x2F, champion = 0x2B;
        string[] names = _memory.ReadNames(_layout.TrainerNames, lance);
        // Giovanni is fought twice before his gym. The Champion's team depends on your starter.
        (int Class, int First, int Last)[] bosses =
            [(brock, 1, 1), (misty, 1, 1), (surge, 1, 1), (erika, 1, 1), (koga, 1, 1), (sabrina, 1, 1), (blaine, 1, 1), (giovanni, 3, 3), (lance, 1, 1), (champion, 1, 3)];
        return [.. bosses.Select(b => new Boss(b.Class == champion ? "Champion" : names[b.Class - 1],
            Enumerable.Range(b.First, b.Last - b.First + 1).Max(n => TopLevel(b.Class, n))))];
    }

    private int TopLevel(int trainerClass, int number)
    {
        const byte ownLevels = 0xFF;
        const int longestTeam = 6;
        uint address = _memory.ReadPointer(_layout.Trainers + (uint)(trainerClass - 1) * 2);
        for (; number > 1; number--)
            address = _memory.SkipPast(address, 0);
        int top = _memory.ReadU8(address);
        if (top == ownLevels)
        {
            top = 0;
            address++;
            for (int i = 0; i < longestTeam && _memory.ReadU8(address) is > 0 and var level; i++, address += 2)
                top = Math.Max(top, level);
        }
        return top is > 0 and <= Formulas.MaxLevel ? top : Formulas.MaxLevel;
    }
}
