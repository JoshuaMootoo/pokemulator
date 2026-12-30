using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.GameBoy.Gen2;

/// <summary>Where Gold, Silver or Crystal keeps the data the tracker needs. Addresses have the bank in front.</summary>
internal sealed record Gen2Layout
{
    /// <param name="Species">Where the ROM says which Pokemon it is.</param>
    /// <param name="Level">Where it says the level, or zero for an egg.</param>
    public sealed record Special(int Area, SpecialKind Kind, uint Species, uint Level, string? Note = null);

    public required string Title { get; init; }

    /// <summary>What the cartridge header has where the title goes, up to the byte that says it is for colour.</summary>
    public required string Header { get; init; }

    public required uint SpeciesNames { get; init; }
    public required uint BaseStats { get; init; }

    /// <summary>Where the pictures and their colours are listed.</summary>
    public required uint Pictures { get; init; }
    public required uint UnownPictures { get; init; }
    public required uint Palettes { get; init; }

    /// <summary>The lists do not say the real bank of a picture, but one the game changes first.</summary>
    public required Func<byte, uint> PictureBank { get; init; }
    public required uint GrowthRates { get; init; }
    public required uint EvolutionsAndMoves { get; init; }
    public required uint Moves { get; init; }
    public required uint MoveNames { get; init; }
    public required uint MoveDescriptions { get; init; }
    public required uint ItemNames { get; init; }
    public required uint TypeNames { get; init; }
    public required uint Landmarks { get; init; }
    public required int LandmarkCount { get; init; }
    public required uint MapGroups { get; init; }

    /// <summary>One after another: Johto grass, Johto water, Kanto grass and Kanto water.</summary>
    public required uint[] WildPokemon { get; init; }
    public required uint SwarmingPokemon { get; init; }
    public required uint FishGroups { get; init; }
    public required uint TimeFishGroups { get; init; }
    public required uint TreeSets { get; init; }

    /// <summary>The first set of tree Pokemon that the game ignores.</summary>
    public required int UsedTreeSets { get; init; }
    public required uint TreeMaps { get; init; }
    public required uint RockMaps { get; init; }
    public required uint ContestPokemon { get; init; }
    public required uint Trainers { get; init; }
    public required uint TrainerNames { get; init; }
    public required uint Trades { get; init; }
    public required int[] TradeAreas { get; init; }
    public required IReadOnlyList<Special> Specials { get; init; }

    /// <summary>The eggs Crystal's Day-Care hands out one of. Zero in Gold and Silver.</summary>
    public uint OddEggs { get; init; }

    // Code
    public required uint GainExperience { get; init; }
    public required uint AnimateExperience { get; init; }
    public required uint UseRareCandy { get; init; }
    public required uint UseItem { get; init; }
    public required uint UseItemNotTime { get; init; }
    public required uint ItemAttributes { get; init; }

    // Memory
    public required uint Player { get; init; }
    public required uint Options { get; init; }
    public required uint StatusFlags { get; init; }
    public required uint Badges { get; init; }
    public required uint BallPocket { get; init; }
    public required uint EventFlags { get; init; }
    public required uint BoxNumber { get; init; }
    public required uint HallOfFameTeams { get; init; }
    public required uint MapGroup { get; init; }
    public required uint BackupMapGroup { get; init; }
    public required uint PartyAddress { get; init; }
    public required uint BoxAddress { get; init; }
    public required uint ContestCatch { get; init; }
    public required uint MapStatus { get; init; }
    public required uint ScriptMode { get; init; }
    public required uint BattleMode { get; init; }
    public required uint BattleType { get; init; }
    public required uint Enemy { get; init; }
    public required uint EnemyStatus { get; init; }
    public required uint LinkMode { get; init; }
    public required uint Screen { get; init; }

    /// <summary>Nothing while the player stands still.</summary>
    public required uint StepFlags { get; init; }

    /// <summary>How far the view has moved since the map was drawn.</summary>
    public required uint Scrolled { get; init; }

    /// <summary>Everyone on the map, starting with the player.</summary>
    public required uint Everyone { get; init; }

    // The save
    /// <summary>What the game saves, ending up as one stretch from <see cref="SavedPlayer"/>, and then a second copy.</summary>
    public required IReadOnlyList<SaveCopy> Save { get; init; }
    public required int SaveLength { get; init; }
    public required uint SaveSum { get; init; }
    public required uint SecondOptions { get; init; }
    public required uint SecondSum { get; init; }
    public required uint TimeOfSave { get; init; }

    /// <summary>The day, which no other clock value follows directly.</summary>
    public required uint Day { get; init; }

    /// <summary>The hour, with minutes and seconds two and four bytes on.</summary>
    public required uint Hour { get; init; }

    public const uint SavedOptions = 0x01A000, SavedPlayer = 0x01A009;

    /// <summary>Zero in Gold and Silver, which have no Battle Tower.</summary>
    public uint InBattleTower { get; init; }

    public PokemonList Party => new(PartyAddress, 6, PokemonShape.Gen2.PartySize);
    public PokemonList CurrentBox => new(BoxAddress, 20, PokemonShape.Gen2.BoxSize);

    /// <summary>Returns null when the loaded game is not one of these.</summary>
    public static Gen2Layout? For(IGameMemory memory)
    {
        const uint title = 0x134;
        const int titleLength = 15;
        Span<byte> header = stackalloc byte[titleLength];
        memory.Read(title, header);
        string name = System.Text.Encoding.ASCII.GetString(header);
        return All.FirstOrDefault(l => l.Header == name) is { } layout
            && memory.ReadText(layout.SpeciesNames, 10) == "BULBASAUR" ? layout : null;
    }

    private const int NewBarkTown = 0x01, VioletCity = 0x06, UnionCave = 0x0A, Route34 = 0x0F, GoldenrodCity = 0x10, Route35 = 0x12,
        Route36 = 0x14, TinTower = 0x17, OlivineCity = 0x1B, WhirlIslands = 0x1F, CianwoodCity = 0x21, MtMortar = 0x23,
        MahoganyTown = 0x24, LakeOfRage = 0x26, BlackthornCity = 0x29, DragonsDen = 0x2A, PewterCity = 0x33, VermilionCity = 0x3D,
        PowerPlant = 0x44, CeladonCity = 0x47, Route14 = 0x4C;

    private const string GoldenrodPrize = "Goldenrod Game Corner prize", CeladonPrize = "Celadon Game Corner prize",
        StarterNote = "One of three", OnLoan = "Yours to look after", RocketTrap = "Team Rocket hideout trap", RocketGenerator = "Team Rocket hideout";

    private static readonly Gen2Layout Gold = new()
    {
        Title = "Pokemon Gold",
        Header = "POKEMON_GLDAAUE",
        SpeciesNames = 0x6C4B74,
        BaseStats = 0x145B0B,
        Pictures = 0x124000,
        UnownPictures = 0x1F4000,
        Palettes = 0x026D3D,
        PictureBank = bank => bank switch { 0x13 => 0x1F, 0x14 => 0x20, 0x1F => 0x2E, _ => bank },
        GrowthRates = 0x145603,
        EvolutionsAndMoves = 0x1067BD,
        Moves = 0x105AFE,
        MoveNames = 0x6C5574,
        MoveDescriptions = 0x6D4000,
        ItemNames = 0x6C4000,
        TypeNames = 0x1449AE,
        Landmarks = 0x246382,
        LandmarkCount = 95,
        MapGroups = 0x2540ED,
        WildPokemon = [0x0A6B35, 0x0A7669, 0x0A77C0, 0x0A7D43],
        SwarmingPokemon = 0x0A7E1C,
        FishGroups = 0x2469F7,
        TimeFishGroups = 0x246BDE,
        TreeSets = 0x2E6470,
        UsedTreeSets = 4,
        TreeMaps = 0x2E63E6,
        RockMaps = 0x2E644D,
        ContestPokemon = 0x257BB8,
        Trainers = 0x0E593E,
        TrainerNames = 0x6C4955,
        Trades = 0x3F4C24,
        TradeAreas = WithoutBattleTower([GoldenrodCity, VioletCity, OlivineCity, BlackthornCity, PewterCity, Route14]),
        Specials = GoldAndSilverSpecials(isGold: true),
        GainExperience = 0x0F6C74,
        AnimateExperience = 0x0F6F5F,
        UseRareCandy = 0x036F68,
        UseItem = 0x0367A6,
        UseItemNotTime = 0x037834,
        ItemAttributes = 0x0168A0,
        Player = 0xD1A1,
        Options = 0xD199,
        StatusFlags = 0xD571,
        Badges = 0xD57C,
        BallPocket = 0xD5FC,
        EventFlags = 0xD7B7,
        BoxNumber = 0xD8BC,
        HallOfFameTeams = 0xD683,
        MapGroup = 0xDA00,
        BackupMapGroup = 0xD9F6,
        PartyAddress = 0xDA22,
        BoxAddress = 0x01AD6C,
        ContestCatch = 0xDCE7,
        MapStatus = 0xD159,
        ScriptMode = 0xD15E,
        BattleMode = 0xD116,
        BattleType = 0xD119,
        Enemy = 0xD0EF,
        EnemyStatus = 0xCB4F,
        LinkMode = 0xD042,
        Screen = 0xC3A0,
        StepFlags = 0xCE85,
        Scrolled = 0xCE81,
        Everyone = 0xD1FD,
        Save =
        [
            new(0xD1A1, SavedPlayer, 0x881),
            new(0xDA22, 0x01A88A, 0x4DF),
            new(0xD1A1, 0x00B5C7, 0x226),
            new(0xD3C7, 0x01BD96, 0x1AA),
            new(0xD571, 0x00AC6B, 0x47D),
            new(0xD9EE, 0x03BE39, 0x34),
            new(0xDA22, 0x00B0E8, 0x4DF),
        ],
        SaveLength = 0xD60,
        SaveSum = 0x01AD69,
        SecondOptions = 0x03BE30,
        SecondSum = 0x03BE6D,
        TimeOfSave = 0xD1E0,
        Day = 0xD1F2,
        Hour = 0xFF96,
    };

    private static readonly Gen2Layout Crystal = new()
    {
        Title = "Pokemon Crystal",
        Header = "PM_CRYSTAL\0BYTE",
        SpeciesNames = 0x147384,
        BaseStats = 0x145424,
        Pictures = 0x484000,
        UnownPictures = 0x494000,
        Palettes = 0x0268CE,
        PictureBank = bank => bank + 0x36u,
        GrowthRates = 0x144EFA,
        EvolutionsAndMoves = 0x1065B1,
        Moves = 0x105AFB,
        MoveNames = 0x725F29,
        MoveDescriptions = 0x0B4B52,
        ItemNames = 0x724000,
        TypeNames = 0x14497B,
        Landmarks = 0x7268C3,
        LandmarkCount = 96,
        MapGroups = 0x254000,
        WildPokemon = [0x0A65E9, 0x0A711D, 0x0A7274, 0x0A77F7],
        SwarmingPokemon = 0x0A78D0,
        FishGroups = 0x246488,
        TimeFishGroups = 0x24666F,
        TreeSets = 0x2E42E8,
        UsedTreeSets = 8,
        TreeMaps = 0x2E425E,
        RockMaps = 0x2E42C5,
        ContestPokemon = 0x257D87,
        Trainers = 0x0E5999,
        TrainerNames = 0x0B41EF,
        Trades = 0x3F4E58,
        TradeAreas = [GoldenrodCity, VioletCity, OlivineCity, BlackthornCity, PewterCity, Route14, PowerPlant],
        Specials = CrystalSpecials(),
        OddEggs = 0x7E756E,
        GainExperience = 0x0F6E3B,
        AnimateExperience = 0x0F7136,
        UseRareCandy = 0x036F14,
        UseItem = 0x036722,
        UseItemNotTime = 0x0377ED,
        ItemAttributes = 0x0167C1,
        Player = 0xD47B,
        Options = 0xCFCC,
        StatusFlags = 0xD84C,
        Badges = 0xD857,
        BallPocket = 0xD8D7,
        EventFlags = 0xDA72,
        BoxNumber = 0xDB72,
        HallOfFameTeams = 0xD95E,
        MapGroup = 0xDCB5,
        BackupMapGroup = 0xDCAD,
        PartyAddress = 0xDCD7,
        BoxAddress = 0x01AD10,
        ContestCatch = 0xDF9C,
        MapStatus = 0xD432,
        ScriptMode = 0xD437,
        BattleMode = 0xD22D,
        BattleType = 0xD230,
        Enemy = 0xD206,
        EnemyStatus = 0xC671,
        LinkMode = 0xC2DC,
        Screen = 0xC4A0,
        StepFlags = 0xD150,
        Scrolled = 0xD14C,
        Everyone = 0xD4D6,
        Save =
        [
            new(0xD47B, SavedPlayer, 0xB7A),
            new(0xD47B, 0x00B209, 0xB7A),
        ],
        SaveLength = 0xB7A,
        SaveSum = 0x01AD0D,
        SecondOptions = 0x00B200,
        SecondSum = 0x00BF0D,
        TimeOfSave = 0xD4BA,
        Day = 0xD4CB,
        Hour = 0xFF94,
        InBattleTower = 0xCFC0,
    };

    public static readonly Gen2Layout[] All =
    [
        Gold,
        Gold with
        {
            Title = "Pokemon Silver",
            Header = "POKEMON_SLVAAXE",
            Specials = GoldAndSilverSpecials(isGold: false),
            UseRareCandy = 0x036F66,
            UseItem = 0x0367A4,
            UseItemNotTime = 0x037832,
            ItemAttributes = 0x016866,
        },
        Crystal,
    ];

    private static Special[] GoldAndSilverSpecials(bool isGold)
    {
        Special[] specials =
        [
            .. Starters(0x1800F6, 0x180138, 0x180174),
            Egg(VioletCity, 0x15924F),
            Gift(Route35, 0x1599FC, OnLoan),
            Gift(CianwoodCity, isGold ? 0x73E6 : 0x73AC, OnLoan, levelAfter: 5),
            Gift(GoldenrodCity, 0x15CC10),
            Gift(MtMortar, 0x119F20, "For beating Kiyo"),
            .. isGold ? Prizes(GoldenrodCity, GoldenrodPrize, 0x15E8CD, 0x15E8FB, 0x15E929) : Prizes(GoldenrodCity, GoldenrodPrize, 0x15E9B2, 0x15E9E0, 0x15EA0E),
            .. Prizes(CeladonCity, CeladonPrize, 0x179BB2, 0x179BE0, 0x179C0E),
            OneOff(Route36, 0x12E1D6),
            OneOff(UnionCave, 0x111775, "Only on Fridays"),
            OneOff(LakeOfRage, 0x124F7A),
            .. new[] { 0x1146FE, 0x114711, 0x114724 }.Select(place => OneOff(MahoganyTown, place, RocketTrap)),
            .. new[] { 0x114DBD, 0x114DE8, 0x114E13 }.Select(place => OneOff(MahoganyTown, place, RocketGenerator)),
            OneOff(TinTower, isGold ? 0x16E929 : 0x16E934),
            OneOff(WhirlIslands, isGold ? 0x11C1B6 : 0x11C1C1),
            OneOff(VermilionCity, 0x13D2AB, "Woken with the Poke Flute channel"),
            .. new[] { 0x2A7D8, 0x2A7DD, 0x2A7E2 }.Select(place => new Special(GameData.Roaming, SpecialKind.OneOff, Rom.At(place), Rom.At(0x2A7E7))),
        ];
        return [.. specials.Select(s => s with { Area = WithoutBattleTower([s.Area])[0] })];
    }

    private static Special[] CrystalSpecials() =>
    [
        .. Starters(0x78CA3, 0x78CE5, 0x78D21),
        Egg(VioletCity, 0x694E2),
        Gift(Route35, 0x69D65, OnLoan),
        Gift(CianwoodCity, 0x730A, OnLoan, levelAfter: 5),
        Gift(GoldenrodCity, 0x54C06),
        Gift(MtMortar, 0x7E22A, "For beating Kiyo"),
        Gift(DragonsDen, 0x18D1D7, "From the Elder"),
        .. Prizes(GoldenrodCity, GoldenrodPrize, 0x56D4A, 0x56D78, 0x56DA6),
        .. Prizes(CeladonCity, CeladonPrize, 0x72811, 0x7283F, 0x7286D),
        OneOff(Route36, 0x194068),
        OneOff(UnionCave, 0x5A324, "Only on Fridays"),
        OneOff(LakeOfRage, 0x7006E),
        .. new[] { 0x6CA43, 0x6CA56, 0x6CA69 }.Select(place => OneOff(MahoganyTown, place, RocketTrap)),
        .. new[] { 0x6D105, 0x6D130, 0x6D15B }.Select(place => OneOff(MahoganyTown, place, RocketGenerator)),
        OneOff(TinTower, 0x1850EA),
        OneOff(TinTower, 0x77256),
        OneOff(WhirlIslands, 0x18C52A),
        OneOff(VermilionCity, 0x1AA9B8, "Woken with the Poke Flute channel"),
        .. new[] { 0x2A2A1, 0x2A2A6 }.Select(place => new Special(GameData.Roaming, SpecialKind.OneOff, Rom.At(place), Rom.At(0x2A2AB))),
    ];

    public const int OddEggArea = Route34;

    private static IEnumerable<Special> Starters(params int[] places) =>
        places.Select(place => new Special(NewBarkTown, SpecialKind.Starter, Rom.At(place), Rom.At(place + 1), StarterNote));

    private static IEnumerable<Special> Prizes(int area, string note, params int[] places) => places.Select(place => Gift(area, place, note));

    private static Special Gift(int area, int place, string? note = null, int levelAfter = 1) =>
        new(area, SpecialKind.Gift, Rom.At(place), Rom.At(place + levelAfter), note);

    private static Special Egg(int area, int place) => new(area, SpecialKind.Egg, Rom.At(place), 0);

    private static Special OneOff(int area, int place, string? note = null) =>
        new(area, SpecialKind.OneOff, Rom.At(place), Rom.At(place + 1), note);

    /// <summary>Crystal's Battle Tower pushed every place after it along by one. The numbers above are Crystal's.</summary>
    private static int[] WithoutBattleTower(int[] areas)
    {
        const int battleTower = 0x1D;
        return [.. areas.Select(area => area > battleTower ? area - 1 : area)];
    }
}
