using System.Buffers.Binary;
using System.Numerics;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.GameBoy.Gen2;

/// <summary>Reads game state out of Gold, Silver or Crystal while it runs.</summary>
internal sealed class Gen2Reader : GameBoyReader
{
    private const int BoxSize = 0x450, MailSize = 0x2F, MostOnMap = 13, PersonSize = 0x28;
    private const uint PartyMail = 0xA600;

    private const int FirstSpecialType = 20; // Types before this are physical.

    private readonly Gen2Tables _tables;

    private Gen2Reader(IGameMemory memory, Gen2Layout layout, Gen2Tables tables)
        : base(memory, tables.Data, PokemonShape.Gen2, layout.Party)
    {
        Layout = layout;
        _tables = tables;
    }

    public Gen2Layout Layout { get; }

    /// <summary>Kept in the save memory, but always up to date.</summary>
    protected override PokemonList CurrentBox => Layout.CurrentBox;

    protected override int CurrentBoxNumber => Memory.ReadU8(Layout.BoxNumber) & 0xF;

    protected override bool CanBeShiny => true;

    protected override bool HasSave => Memory.ReadU16(Gen2Layout.SavedPlayer) == Memory.ReadU16(Layout.Player)
        && Memory.ReadU16(Layout.SaveSum) == SumOfSave();

    protected override bool IsMidStep => Memory.ReadU8(Layout.StepFlags) != 0;

    protected override void SaveGame()
    {
        const int optionsSize = 8;
        const byte noTextScroll = 1 << 4;
        Memory.Write(Layout.TimeOfSave, [Memory.ReadU8(Layout.Day), Memory.ReadU8(Layout.Hour), Memory.ReadU8(Layout.Hour + 2), Memory.ReadU8(Layout.Hour + 4)]);
        byte[] everyone = ReadBytes(Layout.Everyone, MostOnMap * PersonSize);
        Memory.Write(Layout.Everyone, WithoutScrolling(everyone));
        foreach (SaveCopy copy in Layout.Save)
            copy.Run(Memory);
        Memory.Write(Layout.Everyone, everyone);
        new SaveCopy(Layout.Options, Gen2Layout.SavedOptions, optionsSize).Run(Memory);
        Memory.Write(Gen2Layout.SavedOptions, [(byte)(Memory.ReadU8(Layout.Options) & ~noTextScroll)]);
        new SaveCopy(Layout.Options, Layout.SecondOptions, optionsSize).Run(Memory);
        ushort sum = SumOfSave();
        foreach (uint place in (ReadOnlySpan<uint>)[Layout.SaveSum, Layout.SecondSum])
            Memory.Write(place, [(byte)sum, (byte)(sum >> 8)]);

        // The game loads these copies when it starts.
        new SaveCopy(CurrentBox.Address, AddressOf(CurrentBoxNumber), BoxSize - 2).Run(Memory);
        new SaveCopy(PartyMail, 0xA71A, 6 * MailSize).Run(Memory);
        new SaveCopy(0xA834, 0xAA0B, 1 + 10 * MailSize).Run(Memory); // The mailbox.
    }

    /// <summary>
    /// Where people are on screen depends on how far the view has scrolled, which is not saved. Opening the menu puts
    /// that right, and without it the player would seem to stand somewhere else after loading.
    /// </summary>
    private byte[] WithoutScrolling(byte[] everyone)
    {
        const int screenX = 0x17, screenY = 0x18;
        byte[] moved = [.. everyone];
        byte x = Memory.ReadU8(Layout.Scrolled), y = Memory.ReadU8(Layout.Scrolled + 1);
        for (int person = 0; person < moved.Length; person += PersonSize)
        {
            if (moved[person] == 0)
                continue;
            moved[person + screenX] += x;
            moved[person + screenY] += y;
        }
        return moved;
    }

    private ushort SumOfSave()
    {
        var data = new byte[Layout.SaveLength];
        Memory.Read(Gen2Layout.SavedPlayer, data);
        ushort sum = 0;
        foreach (byte value in data)
            sum += value;
        return sum;
    }

    private static uint AddressOf(int box)
    {
        const int perBank = 7;
        const uint firstBank = 2, saveMemory = 0xA000;
        return (firstBank + (uint)(box / perBank)) << 16 | saveMemory + (uint)(box % perBank * BoxSize);
    }

    protected override IEnumerable<PokemonList> Boxes
    {
        get
        {
            const int boxes = 14;
            yield return CurrentBox;
            int current = CurrentBoxNumber;
            for (int box = 0; box < boxes; box++)
            {
                // The current box has an out of date copy among the others.
                if (box != current)
                    yield return CurrentBox with { Address = AddressOf(box) };
            }
        }
    }

    /// <summary>Returns null when the loaded game is not one the tracker understands.</summary>
    public static Gen2Reader? TryCreate(IGameMemory memory) =>
        Gen2Layout.For(memory) is { } layout ? new Gen2Reader(memory, layout, new Gen2Tables(memory, layout)) : null;

    public override GameSnapshot? Read()
    {
        const uint anyTrainer = 0x10000, name = 2; // Keeps a player whose number is zero apart from no player at all.
        const int walkingAround = 2;
        int mapStatus = Memory.ReadU8(Layout.MapStatus);
        string playerName = Memory.ReadText(Layout.Player + name, PokemonList.NameSize);
        // There is no map until a game has started, even though the title screen's menu loads the player's name.
        if (mapStatus == 0 || Memory.ReadU8(Layout.Player + name) == 0 || playerName.Length == 0 || ReadList(Party) is not { } party)
            return null;

        const int wild = 1, trainer = 2;
        int battle = Memory.ReadU8(Layout.BattleMode);
        bool inBattle = battle is wild or trainer;
        bool isTransformed = (Memory.ReadU8(Layout.EnemyStatus) & 0b1000) != 0;
        int badges = Memory.ReadU16(Layout.Badges);
        // Anything the player starts, even the menu, runs as a script.
        bool isFree = !inBattle && mapStatus == walkingAround
            && Memory.ReadU8(Layout.ScriptMode) == 0 && Memory.ReadU8(Layout.ScriptMode + 1) == 0;
        GameBoyPokemon? enemy = WatchEnemy(inBattle, battle == wild, inBattle ? ReadEnemy() : null, isTransformed);

        return new GameSnapshot
        {
            TrainerId = anyTrainer | Memory.ReadU16BigEndian(Layout.Player),
            PlayerName = playerName,
            Area = ReadArea(),
            InOverworld = isFree,
            PlayerIsFree = isFree,
            InBattle = inBattle,
            BattleTypes = inBattle ? ReadBattleTypes(battle == trainer) : BattleTypes.None,
            BattleText = inBattle ? ReadBattleText(Layout.Screen) : null,
            BattleOutcome = OutcomeWith(party),
            Party = party,
            Enemy = enemy,
            Badges = BitOperations.PopCount((uint)badges),
            NextBoss = NextBoss(badges),
            HasPokeBalls = Memory.ReadU8(Layout.BallPocket) > 0,
        };
    }

    public override void UseSetMode()
    {
        const byte setMode = 1 << 6;
        byte options = Memory.ReadU8(Layout.Options);
        if ((options & setMode) == 0)
            Memory.Write(Layout.Options, [(byte)(options | setMode)]);
    }

    protected override uint SpeciesNameAddress(int species) =>
        Layout.SpeciesNames + (uint)((species - 1) * Gen2Tables.SpeciesNameLength);

    /// <summary>The Bug-Catching Contest looks after what you caught until it is judged.</summary>
    protected override GameBoyPokemon? ReadContestCatch()
    {
        Span<byte> raw = stackalloc byte[Shape.PartySize];
        Memory.Read(Layout.ContestCatch, raw);
        return Decode(raw, inParty: true, isEgg: false, "");
    }

    /// <summary>Mail is kept apart from the Pokemon that carry it.</summary>
    protected override void SwapExtras(int first, int second)
    {
        SwapBytes(PartyMail + (uint)(first * MailSize), PartyMail + (uint)(second * MailSize), MailSize);
    }

    public override (int Reached, int Next)? ExperienceAround(int species, int level)
    {
        const int growthRates = 6;
        Span<byte> growth = stackalloc byte[4];
        Memory.Read(Layout.GrowthRates + (uint)Math.Min((int)Memory.ReadU8(_tables.BaseStatsOf(species) + 22), growthRates - 1) * 4, growth);
        return (Formulas.Experience(growth, level), Formulas.Experience(growth, level + 1));
    }

    protected override PokemonSheet ReadSheet(GameBoyPokemon pokemon, ReadOnlySpan<byte> raw, bool inParty)
    {
        Span<byte> info = stackalloc byte[24], growth = stackalloc byte[4];
        Memory.Read(_tables.BaseStatsOf(pokemon.Species), info);
        const int growthRates = 6, heldItem = 1, friendship = 27, met = 29;
        Memory.Read(Layout.GrowthRates + (uint)Math.Min((int)info[22], growthRates - 1) * 4, growth);
        int experience = Formulas.ReadExperience(raw[Shape.Experience..]);
        string first = _tables.TypeName(info[7]), second = _tables.TypeName(info[8]);

        return new PokemonSheet
        {
            Pokemon = pokemon,
            Species = Data.SpeciesName(pokemon.Species),
            Level = pokemon.Level,
            InParty = inParty,
            Gender = GenderOf(pokemon.Dvs, info[13]),
            Types = first == second ? [first] : [first, second],
            Ability = null,
            AbilityDescription = null,
            Nature = null,
            HeldItem = raw[heldItem] == 0 ? null : _tables.ItemName(raw[heldItem]),
            Status = inParty ? Conditions.FromFlags(raw[Shape.Status]).Name() : null,
            Met = MetText(raw[met], raw[met + 1]),
            Friendship = pokemon.IsEgg ? null : raw[friendship],
            ExperienceToNextLevel = pokemon.Level >= Formulas.MaxLevel ? null : Math.Max(0, Formulas.Experience(growth, pokemon.Level + 1) - experience),
            UsesOldStats = true,
            Stats = ReadStats(pokemon, raw, info, inParty),
            Moves = ReadMoves(raw),
            NextMove = _tables.NextMove(pokemon.Species, pokemon.Level),
        };
    }

    private static Gender GenderOf(ushort dvs, byte ratio)
    {
        const byte alwaysMale = 0, alwaysFemale = 0xFE, none = 0xFF;
        int attackThenSpeed = dvs >> 8 & 0xF0 | dvs >> 4 & 0x0F;
        return ratio switch
        {
            none => Gender.None,
            alwaysMale => Gender.Male,
            alwaysFemale => Gender.Female,
            _ => ratio < attackThenSpeed ? Gender.Male : Gender.Female,
        };
    }

    /// <summary>Only Crystal notes where a Pokemon was met. Elsewhere both bytes are zero.</summary>
    private string? MetText(byte timeAndLevel, byte trainerAndPlace)
    {
        const int hatched = 1;
        int level = timeAndLevel & 0x3F, place = trainerAndPlace & 0x7F;
        if (level == 0 || !Data.HasArea(place))
            return null;
        return level == hatched ? $"Hatched at {Data.AreaName(place)}" : $"Met at {Data.AreaName(place)}, level {level}";
    }

    protected override void AddStats(GameBoyPokemon pokemon, Span<byte> raw)
    {
        const int special = 4;
        Span<byte> info = stackalloc byte[24];
        Memory.Read(_tables.BaseStatsOf(pokemon.Species), info);
        for (int stat = 0; stat < 6; stat++)
        {
            int shared = Math.Min(stat, special), trained = BinaryPrimitives.ReadUInt16BigEndian(raw[(Shape.StatExperience + shared * 2)..]);
            BinaryPrimitives.WriteUInt16BigEndian(raw[(Shape.MaxHp + stat * 2)..],
                (ushort)Formulas.Stat(stat == 0, info[1 + stat], Formulas.Dv(pokemon.Dvs, shared), trained, pokemon.Level));
        }
        if (!pokemon.IsEgg)
            raw.Slice(Shape.MaxHp, 2).CopyTo(raw[Shape.Hp..]);
    }

    protected override bool HoldsMail(uint pokemon) => Memory.ReadU8(pokemon + 1) is 0x9E or 0xB5 or (>= 0xB8 and <= 0xBD);

    private List<StatLine> ReadStats(GameBoyPokemon pokemon, ReadOnlySpan<byte> raw, ReadOnlySpan<byte> info, bool inParty)
    {
        // In the game's order, with the two Special stats sharing a DV and stat experience. Speed is shown last.
        ReadOnlySpan<string> names = ["HP", "Attack", "Defense", "Speed", "Sp. Atk", "Sp. Def"];
        ReadOnlySpan<int> order = [0, 1, 2, 4, 5, 3];
        const int special = 4;
        var stats = new List<StatLine>(names.Length);
        foreach (int stat in order)
        {
            int shared = Math.Min(stat, special), dv = Formulas.Dv(pokemon.Dvs, shared);
            int trained = BinaryPrimitives.ReadUInt16BigEndian(raw[(Shape.StatExperience + shared * 2)..]);
            int value = inParty ? BinaryPrimitives.ReadUInt16BigEndian(raw[(Shape.MaxHp + stat * 2)..])
                : Formulas.Stat(stat == 0, info[1 + stat], dv, trained, pokemon.Level);
            stats.Add(new StatLine(names[stat], value, dv, trained, 0));
        }
        return stats;
    }

    private List<MoveLine> ReadMoves(ReadOnlySpan<byte> raw)
    {
        const int moveSize = 7;
        var moves = new List<MoveLine>(4);
        Span<byte> info = stackalloc byte[moveSize];
        for (int slot = 0; slot < 4; slot++)
        {
            int move = raw[Shape.Moves + slot], pp = raw[Shape.Pp + slot];
            if (move == 0)
                continue;
            Memory.Read(Layout.Moves + (uint)((move - 1) * moveSize), info);
            int power = info[2], type = info[3], basePp = info[5];
            moves.Add(new MoveLine(_tables.MoveName(move), _tables.TypeName(type),
                power == 0 ? MoveCategory.Status : type < FirstSpecialType ? MoveCategory.Physical : MoveCategory.Special,
                power, Accuracy: (int)Math.Round(info[4] / 2.55), Pp: pp & 0x3F, MaxPp: basePp + basePp / 5 * (pp >> 6), _tables.MoveDescription(move)));
        }
        return moves;
    }

    private GameBoyPokemon? ReadEnemy()
    {
        // The Pokemon in battle are laid out a little differently.
        const int dvs = 6, level = 13, currentHp = 16, maxHp = 18, size = 20, mostHp = 999;
        Span<byte> raw = stackalloc byte[size];
        Memory.Read(Layout.Enemy, raw);
        int hp = BinaryPrimitives.ReadUInt16BigEndian(raw[currentHp..]), most = BinaryPrimitives.ReadUInt16BigEndian(raw[maxHp..]);
        if (raw[0] is 0 or > 251 || raw[level] is 0 or > Formulas.MaxLevel || most is 0 or > mostHp || hp > most)
            return null;
        // Whatever is caught is given the player's number.
        return Make(raw[0], raw[level], hp, most, BinaryPrimitives.ReadUInt16BigEndian(raw[dvs..]),
            Memory.ReadU16BigEndian(Layout.Player), Data.SpeciesName(raw[0]));
    }

    private int ReadArea()
    {
        int area = _tables.AreaOf(Memory.ReadU8(Layout.MapGroup), Memory.ReadU8(Layout.MapGroup + 1));
        return area != 0 ? area : _tables.AreaOf(Memory.ReadU8(Layout.BackupMapGroup), Memory.ReadU8(Layout.BackupMapGroup + 1));
    }

    private BattleTypes ReadBattleTypes(bool isTrainer)
    {
        const int canLose = 1, tutorial = 3, contest = 6;
        if (Memory.ReadU8(Layout.LinkMode) != 0)
            return BattleTypes.Link;
        if (Layout.InBattleTower != 0 && (Memory.ReadU8(Layout.InBattleTower) & 1) != 0)
            return BattleTypes.BattleTower;
        int type = Memory.ReadU8(Layout.BattleType);
        if (isTrainer)
            return type == canLose ? BattleTypes.Trainer | BattleTypes.FirstBattle : BattleTypes.Trainer;
        return type switch
        {
            tutorial => BattleTypes.WallyTutorial,
            contest => BattleTypes.Safari,
            _ => BattleTypes.None,
        };
    }

    private int? NextBoss(int badges)
    {
        const int beatKaren = 0x5BB, redIsGone = 0x762;
        return Gen2Tables.NextBoss(badges, isChampion: Memory.ReadU8(Layout.HallOfFameTeams) > 0,
            ReadBit(Layout.EventFlags, beatKaren), ReadBit(Layout.EventFlags, redIsGone));
    }
}
