using System.Runtime.InteropServices;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Gen3;
using Pokemulator.Core.Tracking;
using static Pokemulator.Tests.FakeRom;

namespace Pokemulator.Tests;

/// <summary>
/// Plays every supported game and version as a fake ROM on the real mGBA core. These prove the app follows
/// each game's own layout, not that the layouts are right, which needs the real games.
/// </summary>
public sealed class OtherGamesTests : IDisposable
{
    private const uint Player = 0x1234ABCD;
    private readonly string _directory = Directory.CreateTempSubdirectory("pokemulator").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    public static TheoryData<int> Every => [.. Enumerable.Range(0, GameLayouts.All.Length)];

    public static TheoryData<int> KantoOnly =>
        [.. Enumerable.Range(0, GameLayouts.All.Length).Where(i => GameLayouts.All[i].Family == GameFamily.FireRedLeafGreen)];

    [Fact]
    public void Each_version_is_listed_once_with_everything_its_family_needs()
    {
        string[] versions = [.. GameLayouts.All.SelectMany(l => l.Revisions.Select(r => $"{l.Code} {r}"))];
        Assert.Equal(11, versions.Length);
        Assert.Equal(versions, versions.Distinct());
        Assert.All(GameLayouts.All, l => Assert.Equal(l.Family.Gifts.Length, l.Gifts.Length));
    }

    [SkippableTheory]
    [MemberData(nameof(Every))]
    public void Tracks_a_playthrough(int version)
    {
        RequireCore();
        GameLayout layout = GameLayouts.All[version];
        int town = layout.Family.FirstArea, first = town + 13, second = town + 14;
        FakeRom rom = Create(layout);
        rom.SetAreaName(first, "FIRST ROUTE");
        rom.SetBoss(layout.Family.Bosses[0][0], "LEADER", 12, 14);
        rom.SetBoss(layout.Family.Bosses[1][0], "OTHER", 21);
        rom.SetSpecies(layout.Gifts[3].Species, Pikachu);
        rom
            .SetBox(10, 0, PokemonBytes.Make(77, Player, Bulbasaur, "Boxed"))
            .SetParty(10, 0, PokemonBytes.Make(1000, Player, Mudkip, "Muddy", level: 5))
            .LoadSave(10, Player, "JOSH")
            .Walk(10, town)
            .GivePokeBalls(150)
            .Walk(160, first)
            .StartBattle(200, BattleTypes.None, PokemonBytes.Make(2001, Player, Poochyena, "POOCHYENA", level: 3))
            .SetParty(300, 1, PokemonBytes.Make(2001, Player, Poochyena, "Biter", level: 3))
            .EndBattle(300, BattleOutcome.Caught)
            .Walk(400, second)
            .StartBattle(450, BattleTypes.None, PokemonBytes.Make(3002, Player, Wurmple, "WURMPLE"))
            .EndBattle(550, BattleOutcome.Won)
            .StartBattle(650, BattleTypes.Trainer, PokemonBytes.Make(4003, 5, Zigzagoon, "ZIGZAGOON"))
            .SetHp(750, 1, 0)
            .EndBattle(850, BattleOutcome.Won)
            .SetBadges(900, 1);

        Play(rom, 1000, out GameReader reader, out NuzlockeTracker tracker);

        NuzlockeRun run = tracker.Run!;
        Assert.Equal(("JOSH", 1), (run.PlayerName, run.Badges));
        Assert.Equal([(first, EncounterStatus.Caught), (second, EncounterStatus.Missed)], run.Encounters.Select(e => (e.Area, e.Status)));
        Assert.Equal(["Biter", "Boxed", "Muddy"], run.Pokemon.Select(p => p.Nickname).Order(StringComparer.Ordinal));
        Assert.Equal("Biter", Assert.Single(run.Pokemon, p => p.IsDead).Nickname);
        Assert.Equal("First Route", reader.Data.AreaName(first));
        Assert.Equal(layout.Title, reader.Data.Title);
        Assert.Equal([new Boss("Leader", 14), new Boss("Other", 21)], reader.Data.Bosses.Take(2));
        Assert.Contains(reader.Data.Encounters, a => a.Area == layout.Family.Gifts[3].Area && a.Special.Any(s => s.Species == Pikachu));
    }

    [Fact]
    public void Emeralds_legendaries_are_wild_encounters()
    {
        const uint rayquaza = 1u << 30;
        Assert.Equal(BattleTypes.None, GameFamily.Emerald.BattleTypes(rayquaza) & BattleTypes.NotWild);
    }

    [SkippableTheory]
    [MemberData(nameof(KantoOnly))]
    public void Losing_to_the_rival_in_the_lab_is_not_a_death(int version)
    {
        RequireCore();
        FakeRom rom = Create(GameLayouts.All[version])
            .SetParty(10, 0, PokemonBytes.Make(1000, Player, Mudkip, "Muddy"))
            .LoadSave(10, Player, "JOSH")
            .Walk(10, 88)
            .StartBattle(200, BattleTypes.Trainer | BattleTypes.FirstBattle, PokemonBytes.Make(4003, 5, Zigzagoon, "ZIGZAGOON"))
            .SetHp(300, 0, 0)
            .EndBattle(400, BattleOutcome.Lost)
            .SetHp(500, 0, 20);

        Play(rom, 600, out _, out NuzlockeTracker tracker);

        Assert.False(tracker.Run!.HasFailed);
        Assert.All(tracker.Run.Pokemon, p => Assert.False(p.IsDead));
    }

    [SkippableTheory]
    [MemberData(nameof(KantoOnly))]
    public void Ignores_the_replay_of_old_events_after_loading_a_save(int version)
    {
        RequireCore();
        GameLayout layout = GameLayouts.All[version];
        FakeRom rom = Create(layout)
            .SetParty(10, 0, PokemonBytes.Make(1000, Player, Mudkip, "Muddy"))
            .LoadSave(10, Player, "JOSH")
            .SetBadges(10, 2)
            .Walk(10, 88)
            .At(200, layout.QuestLogState, 2)
            .SetBadges(200, 0)
            .SetHp(200, 0, 0)
            .SetHp(300, 0, 20)
            .SetBadges(300, 2)
            .At(301, layout.QuestLogState, 0);

        Play(rom, 400, out _, out NuzlockeTracker tracker);

        Assert.All(tracker.Run!.Pokemon, p => Assert.False(p.IsDead));
        Assert.DoesNotContain(tracker.Run.Events, e => e.Kind == RunEventKind.BadgeEarned);
    }

    [SkippableTheory]
    [MemberData(nameof(KantoOnly))]
    public void Ghosts_do_not_use_up_an_area_but_legendaries_and_scripted_battles_do(int version)
    {
        RequireCore();
        const uint wildScripted = 1 << 17, legendary = 1 << 13 | 1 << 18, ghost = 1 << 15;
        byte[] wild = PokemonBytes.Make(3002, Player, Wurmple, "WURMPLE");
        FakeRom rom = Create(GameLayouts.All[version])
            .SetParty(10, 0, PokemonBytes.Make(1000, Player, Mudkip, "Muddy"))
            .LoadSave(10, Player, "JOSH")
            .GivePokeBalls(10)
            .Walk(10, 140)
            .StartBattle(200, ghost, wild)
            .EndBattle(250, BattleOutcome.Ran)
            .Walk(300, 112)
            .StartBattle(350, wildScripted, wild)
            .EndBattle(400, BattleOutcome.Won)
            .Walk(450, 139)
            .StartBattle(500, legendary, wild)
            .EndBattle(550, BattleOutcome.Won);

        Play(rom, 600, out _, out NuzlockeTracker tracker);

        Assert.Equal([112, 139], tracker.Run!.Encounters.Select(e => e.Area));
    }

    [SkippableTheory]
    [MemberData(nameof(Every))]
    public void Blocks_are_found_from_what_the_code_does_and_undone_afterwards(int version)
    {
        RequireCore();
        GameLayout layout = GameLayouts.All[version];
        FakeRom rom = Create(layout);
        uint gain = layout.GainExperience.Address + 0x40, ball = layout.UsePokeBall.Address;
        rom.SetCode(gain, 0x2864, 0xD112);
        rom.SetCode(gain + 0x80, 0x2964, 0xD04B);
        foreach (CodeRange use in layout.UseItem)
            rom.SetCode(use.Address + 0x10, 0x2864, 0xD024);
        int distance = (int)layout.IsStorageFull - (int)(ball + 6 + 4);
        rom.SetCode(ball, 0xB510, 0x0600, 0x0E04,
            (ushort)(0xF000 | distance >> 12 & 0x7FF), (ushort)(0xF800 | distance >> 1 & 0x7FF), 0x0600);
        rom.SetCode(layout.BoxFullMessage, Gen3Text.Encode("The BOX is full."));

        using var emulator = new Emulator(rom.Save(_directory), Path.Combine(_directory, "a.sav"));
        var enforcer = new RuleEnforcer(emulator, GameReader.TryCreate(emulator)!);
        Assert.Empty(enforcer.Unavailable);
        byte[] before = ReadRom(emulator);

        enforcer.Apply(new Restrictions { LevelCap = 20, BlockPokeBalls = true, BlockBattleItems = true }, Moments.InBattle);
        Assert.Equal(0xDB122814u, emulator.ReadU32(gain));
        Assert.Equal(0xDA4B2914u, emulator.ReadU32(gain + 0x80));
        Assert.All(layout.UseItem, use => Assert.Equal(0xDA242814u, emulator.ReadU32(use.Address + 0x10)));
        Assert.Equal(0x46C02001u, emulator.ReadU32(ball + 6));
        foreach (CodeRange item in layout.UseBattleItem)
        {
            Assert.Equal(0x0600B510u, emulator.ReadU32(item.Address));
            Assert.Equal(0x2001, emulator.ReadU16(item.Address + 6));
            int jump = emulator.ReadU16(item.Address + 8);
            Assert.Equal(0b11100, jump >> 11);
            Assert.Equal(ball + 10, item.Address + 8 + 4 + (uint)((jump & 0x7FF) << 21 >> 20));
        }

        enforcer.Apply(new Restrictions(), Moments.InBattle);
        Assert.Equal(before, ReadRom(emulator));
    }

    [SkippableFact]
    public void Says_which_rules_a_game_with_unfamiliar_code_cannot_enforce()
    {
        RequireCore();
        using var session = new GameSession(Create(GameLayouts.All[^1]).Save(_directory), _directory, new NoAudio());
        Assert.Equal(["the level cap", "one catch per area", "no items in battle"], session.UnavailableRules);
    }

    private static FakeRom Create(GameLayout layout) => new(layout: layout);

    private void Play(FakeRom rom, int frames, out GameReader reader, out NuzlockeTracker tracker)
    {
        using var emulator = new Emulator(rom.Save(_directory), Path.Combine(_directory, "a.sav"));
        reader = GameReader.TryCreate(emulator)!;
        tracker = new NuzlockeTracker(reader.Data, new RunStore(Path.Combine(_directory, "runs")));
        for (int frame = 0; frame < frames; frame++)
        {
            emulator.RunFrame(GameKeys.None);
            if (reader.Read() is { } game)
                tracker.Update(game, reader.ReadBoxes);
        }
    }

    private static byte[] ReadRom(Emulator emulator)
    {
        var rom = new byte[0x700000];
        emulator.Read(0x08000000, rom);
        return rom;
    }

    private static void RequireCore() => Skip.IfNot(
        NativeLibrary.TryLoad("nuzcore", typeof(Emulator).Assembly, null, out _),
        "libnuzcore has not been built for this computer. See the README.");

    private sealed class NoAudio : IAudioSink
    {
        public void Write(ReadOnlySpan<short> stereoSamples) { }
    }
}
