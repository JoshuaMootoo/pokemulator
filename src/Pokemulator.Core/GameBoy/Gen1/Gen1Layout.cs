using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.GameBoy.Gen1;

/// <summary>Where one of the first generation's games keeps the data the tracker needs. Addresses have the bank in front.</summary>
internal sealed record Gen1Layout
{
    /// <param name="Species">Where the ROM says which Pokemon it is.</param>
    /// <param name="Level">Where it says the level, or a small number that is the level itself.</param>
    public sealed record Special(int Map, SpecialKind Kind, uint Species, uint Level, string? Note = null)
    {
        private const uint HighestLevel = 100;

        public int ReadLevel(IGameMemory memory) => Level <= HighestLevel ? (int)Level : memory.ReadU8(Level);
    }

    public required string Title { get; init; }

    /// <summary>The title in the cartridge header.</summary>
    public required string Header { get; init; }

    public required uint SpeciesNames { get; init; }
    public required uint PokedexOrder { get; init; }
    public required uint BaseStats { get; init; }

    /// <summary>Red and Blue keep Mew's stats apart from the rest. Zero in Yellow.</summary>
    public uint MewBaseStats { get; init; }

    /// <summary>Which palette each Pokemon has, by its Pokedex number, and the palettes.</summary>
    public required uint PaletteOfSpecies { get; init; }
    public required uint Palettes { get; init; }
    public required uint EvolutionsAndMoves { get; init; }
    public required uint Moves { get; init; }
    public required uint MoveNames { get; init; }
    public required uint TypeNames { get; init; }
    public required uint GrowthRates { get; init; }
    public required uint OutdoorMaps { get; init; }
    public required uint IndoorMaps { get; init; }
    public required uint WildPokemon { get; init; }
    public required uint OldRod { get; init; }
    public required uint GoodRod { get; init; }
    public required uint SuperRod { get; init; }

    /// <summary>Yellow writes the Super Rod's four Pokemon beside each map, where the others point to a group.</summary>
    public bool SuperRodIsInline { get; init; }
    public required uint Trainers { get; init; }
    public required uint TrainerNames { get; init; }
    public required uint Trades { get; init; }

    /// <summary>The map for each trade, or -1 for those never used.</summary>
    public required int[] TradeMaps { get; init; }
    public required IReadOnlyList<Special> Specials { get; init; }

    // Code
    public required uint GainExperience { get; init; }
    public required uint UseVitamin { get; init; }
    public required uint UseItemTable { get; init; }
    public required uint UseItemNotTime { get; init; }

    /// <summary>Most of Yellow's variables are one byte earlier than in Red and Blue.</summary>
    public uint VariableShift { get; init; }

    public PokemonList Party => new(0xD163 - VariableShift, 6, PokemonShape.Gen1.PartySize);
    public PokemonList CurrentBox => new(0xDA80 - VariableShift, 20, PokemonShape.Gen1.BoxSize);
    public uint PlayerName => 0xD158 - VariableShift;
    public uint PlayerId => 0xD359 - VariableShift;
    public uint CurrentMap => 0xD35E - VariableShift;
    public uint Options => 0xD355 - VariableShift;
    public uint Badges => 0xD356 - VariableShift;
    public uint Bag => 0xD31D - VariableShift;
    public uint BoxNumber => 0xD5A0 - VariableShift;
    public uint HallOfFameTeams => 0xD5A2 - VariableShift;
    public uint EventFlags => 0xD747 - VariableShift;
    public uint ScriptedMovement => 0xD730 - VariableShift;
    public uint ClockRunning => 0xD732 - VariableShift;
    public uint InBattle => 0xD057 - VariableShift;
    public uint Opponent => 0xD059 - VariableShift;
    public uint BattleType => 0xD05A - VariableShift;
    public uint LinkState => 0xD12B - VariableShift;
    public uint EnemyStatus => 0xD069 - VariableShift;
    public uint Enemy => 0xCFE5 - VariableShift;
    public uint FontLoaded => 0xCFC4 - VariableShift;
    public uint Screen => 0xC3A0;
    public uint IgnoredButtons => 0xCD6B;
    public uint StepsLeft => 0xCFC5 - VariableShift;

    /// <summary>What the game saves, which ends up as one stretch from <see cref="SavedName"/> to its sum.</summary>
    public IReadOnlyList<SaveCopy> Save =>
    [
        new(PlayerName, SavedName, 11),
        new(0xD2F7 - VariableShift, 0x01A5A3, 0x789),
        new(0xC100, 0x01AD2C, 0x200), // Everyone on the map.
        new(Party.Address, 0x01AF2C, 0x194),
        new(CurrentBox.Address, 0x01B0C0, 0x462),
        new(0xFFD7, 0x01B522, 1), // Whether water and flowers move.
    ];

    public const uint SavedName = 0x01A598, SavedPlayerId = 0x01A605, SaveSum = 0x01B523;

    /// <summary>Returns null when the loaded game is not one of these.</summary>
    public static Gen1Layout? For(IGameMemory memory)
    {
        const uint title = 0x134, version = 0x14C;
        const int titleLength = 15;
        Span<byte> header = stackalloc byte[titleLength];
        memory.Read(title, header);
        string name = System.Text.Encoding.ASCII.GetString(header).TrimEnd('\0');
        // Copies in other languages share the title, but not the names of the Pokemon.
        return All.FirstOrDefault(l => l.Header == name) is { } layout && memory.ReadU8(version) == 0
            && memory.ReadText(layout.SpeciesNames, 10) == "RHYDON" ? layout : null;
    }

    private const string PrizeNote = "Celadon Game Corner prize";
    private const string DojoNote = "One of two, for beating the Fighting Dojo", LooksLikeItem = "Looks like an item";

    private static readonly Gen1Layout Red = new()
    {
        Title = "Pokemon Red",
        Header = "POKEMON RED",
        SpeciesNames = 0x07421E,
        PokedexOrder = 0x105024,
        BaseStats = 0x0E43DE,
        PaletteOfSpecies = 0x1C65C8,
        Palettes = 0x1C6660,
        MewBaseStats = 0x01425B,
        EvolutionsAndMoves = 0x0E705C,
        Moves = 0x0E4000,
        MoveNames = 0x2C4000,
        TypeNames = 0x097DAE,
        GrowthRates = 0x16501D,
        OutdoorMaps = 0x1C5313,
        IndoorMaps = 0x1C5382,
        WildPokemon = 0x034EEB,
        OldRod = 0x036252,
        GoodRod = 0x03627F,
        SuperRod = 0x036919,
        Trainers = 0x0E5D3B,
        TrainerNames = 0x0E59FF,
        Trades = 0x1C5B7B,
        TradeMaps = [0x56, 0x30, -1, 0xAA, 0xC4, 0xBF, 0x3F, 0xA8, 0xA8, 0x47],
        GainExperience = 0x15524F,
        UseVitamin = 0x035AB4,
        UseItemTable = 0x0355E1,
        UseItemNotTime = 0x036581,
        Specials = RedAndBlueSpecials(fossilLevel: 0x75DB5),
    };

    private static readonly Gen1Layout Yellow = new()
    {
        Title = "Pokemon Yellow",
        Header = "POKEMON YELLOW",
        VariableShift = 1,
        SpeciesNames = 0x3A4000,
        PokedexOrder = 0x1050B1,
        BaseStats = 0x0E43DE,
        PaletteOfSpecies = 0x1C6921,
        Palettes = 0x1C6AF9, // The ones for the Game Boy Color.
        EvolutionsAndMoves = 0x0E71E5,
        Moves = 0x0E4000,
        MoveNames = 0x2F4000,
        TypeNames = 0x097D63,
        GrowthRates = 0x164E73,
        OutdoorMaps = 0x1C539C,
        IndoorMaps = 0x1C540B,
        WildPokemon = 0x034B95,
        OldRod = 0x0360FF,
        GoodRod = 0x03612C,
        SuperRod = 0x3D5EDA,
        SuperRodIsInline = true,
        Trainers = 0x0E5DD1,
        TrainerNames = 0x0E597E,
        Trades = 0x1C5C1D,
        TradeMaps = [0x56, 0x30, -1, 0xAA, -1, 0xBF, -1, 0xA8, 0xA8, 0x47],
        GainExperience = 0x15525F,
        UseVitamin = 0x0358A7,
        UseItemTable = 0x035307,
        UseItemNotTime = 0x0364B5,
        Specials =
        [
            new(0x00, SpecialKind.Starter, Rom.At(0x1CB41), 5),
            new(0x44, SpecialKind.Gift, Rom.At(0xF21C0), Rom.At(0xF21BF), "Sold in the Pokemon Center"),
            new(0x03, SpecialKind.Gift, Rom.At(0x1CF8C), Rom.At(0x1CF8B), "Once Pikachu likes you"),
            new(0x23, SpecialKind.Gift, Rom.At(0x515AF), Rom.At(0x515AE)),
            new(0x05, SpecialKind.Gift, Rom.At(0xF1A45), Rom.At(0xF1A44), "After beating Lt. Surge"),
            new(0x84, SpecialKind.Gift, Rom.At(0x1D652), Rom.At(0x1D651)),
            new(0xB1, SpecialKind.Gift, Rom.At(0x5CE0D), Rom.At(0x5CE25), DojoNote),
            new(0xB1, SpecialKind.Gift, Rom.At(0x5CE55), Rom.At(0x5CE6D), DojoNote),
            new(0xD4, SpecialKind.Gift, Rom.At(0x51DD6), Rom.At(0x51DD5)),
            .. Fossils(first: 0x61050, level: 0x75630),
            .. Prizes(first: 0x528EA),
            .. Snorlax(0x594CC, 0x5980C),
            .. PowerPlant(first: 0x1DCDF),
            new(0xA2, SpecialKind.OneOff, Rom.At(0x46B5A), Rom.At(0x46B5B)),
            new(0xC2, SpecialKind.OneOff, Rom.At(0x519A5), Rom.At(0x519A6)),
            new(0xE3, SpecialKind.OneOff, Rom.At(0x461A5), Rom.At(0x461A6)),
        ],
    };

    public static readonly Gen1Layout[] All =
    [
        Red,
        Red with { Title = "Pokemon Blue", Header = "POKEMON BLUE", Specials = RedAndBlueSpecials(fossilLevel: 0x75DB6) },
        Yellow,
    ];

    private static Special[] RedAndBlueSpecials(int fossilLevel) =>
    [
        new(0x00, SpecialKind.Starter, Rom.At(0x1D115), 5),
        new(0x00, SpecialKind.Starter, Rom.At(0x1D126), 5),
        new(0x00, SpecialKind.Starter, Rom.At(0x1D104), 5),
        new(0x44, SpecialKind.Gift, Rom.At(0x49320), Rom.At(0x4931F), "Sold in the Pokemon Center"),
        new(0x84, SpecialKind.Gift, Rom.At(0x1DD49), Rom.At(0x1DD48)),
        new(0xB1, SpecialKind.Gift, Rom.At(0x5CF17), Rom.At(0x5CF2F), DojoNote),
        new(0xB1, SpecialKind.Gift, Rom.At(0x5CF5F), Rom.At(0x5CF77), DojoNote),
        new(0xD4, SpecialKind.Gift, Rom.At(0x51DAD), Rom.At(0x51DAC)),
        .. Fossils(first: 0x61064, fossilLevel),
        .. Prizes(first: 0x5298A),
        .. Snorlax(0x59630, 0x59970),
        .. PowerPlant(first: 0x1E3D5),
        new(0xA2, SpecialKind.OneOff, Rom.At(0x468E8), Rom.At(0x468E9)),
        new(0xC2, SpecialKind.OneOff, Rom.At(0x51963), Rom.At(0x51964)),
        new(0xE3, SpecialKind.OneOff, Rom.At(0x45F44), Rom.At(0x45F45)),
    ];

    private static IEnumerable<Special> Fossils(int first, int level)
    {
        string[] fossils = ["Revived from the Old Amber", "Revived from the Helix Fossil", "Revived from the Dome Fossil"];
        // Each is loaded by one instruction, four bytes after the last.
        return fossils.Select((note, i) => new Special(0xAA, SpecialKind.Gift, Rom.At(first + i * 4), Rom.At(level), note));
    }

    private static IEnumerable<Special> Prizes(int first) =>
        Enumerable.Range(0, 6).Select(i => new Special(0x89, SpecialKind.Gift, Rom.At(first + i * 2), Rom.At(first + i * 2 + 1), PrizeNote));

    private static IEnumerable<Special> Snorlax(params int[] places) =>
        places.Select((place, i) => new Special(i == 0 ? 0x17 : 0x1B, SpecialKind.OneOff, Rom.At(place), Rom.At(place + 5), "Woken with the Poke Flute"));

    /// <summary>Eight disguised as items, then Zapdos.</summary>
    private static IEnumerable<Special> PowerPlant(int first)
    {
        const int objectSize = 8, disguised = 8;
        return Enumerable.Range(0, disguised + 1).Select(i => new Special(0x53, SpecialKind.OneOff,
            Rom.At(first + i * objectSize), Rom.At(first + i * objectSize + 1), i < disguised ? LooksLikeItem : null));
    }
}
