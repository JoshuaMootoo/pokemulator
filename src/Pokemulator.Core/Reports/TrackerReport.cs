using System.Globalization;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Sprites;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Core.Reports;

public enum EncounterList
{
    /// <summary>Every area in the game.</summary>
    All,

    /// <summary>Areas appear once the player has been there.</summary>
    Visited,

    /// <summary>Only what the player has already met.</summary>
    Hidden,
}

public enum TrackerTab { Pokemon, Encounters, History }

/// <summary>One entry in the tracker.</summary>
/// <param name="PokemonKey">Set when the entry is a Pokemon, to open its details.</param>
/// <param name="Area">Set when the entry is an area.</param>
/// <param name="HasEncounter">Whether the area's encounter is used, and so can be cleared.</param>
/// <param name="Sprite">The Pokemon it is about, if there is one.</param>
/// <param name="IsHere">Whether the player is in the area.</param>
/// <param name="Lines">What the entry shows once opened.</param>
public sealed record ReportRow(ReportLine Title, string Detail, string? PokemonKey = null, int? Area = null, string? AreaName = null,
    bool HasEncounter = false, SpriteKey? Sprite = null, bool IsHere = false)
{
    public IReadOnlyList<ReportLine> Lines { get; init; } = [];
}

/// <summary>The full Nuzlocke record in words, for one tab of the tracker.</summary>
/// <param name="Note">Shown in place of the rows when there are none.</param>
public sealed record TrackerReport(ReportLine Summary, string? Note, IReadOnlyList<ReportRow> Rows)
{
    /// <param name="showSpecial">Whether to list gifts, trades and one-off battles.</param>
    /// <param name="hideGifts">Whether to keep which Pokemon a gift, egg or trade gives secret until the player has it.</param>
    public static TrackerReport Read(GameSession session, TrackerTab tab, EncounterList list, bool showSpecial, bool hideGifts)
    {
        TrackerReport? report = null;
        session.Synchronized(() => report = session.Tracker is { } tracker && session.Data is { } data
            ? tracker.Run is { } run ? Describe(run, tracker, session.Latest, data, tab, list, showSpecial, hideGifts)
                : new TrackerReport(new ReportLine("Waiting for your first Pokemon"), "Tracking starts by itself once you are walking around with a Pokemon.", [])
            : new TrackerReport(new ReportLine("Tracking is off"), "This game plays normally, but tracking only supports the English versions of the main Pokemon games from Red and Blue to Black 2 and White 2, including randomised copies, and Pokemon Unbound and Renegade Platinum.", []));
        return report!;
    }

    private static TrackerReport Describe(NuzlockeRun run, NuzlockeTracker tracker, GameSnapshot? game, GameData data,
        TrackerTab tab, EncounterList list, bool showSpecial, bool hideGifts)
    {
        string summary = $"Run {run.Number}  ·  {(run.HasFailed ? "Over" : run.IsCompleted ? "Complete" : run.PlayerName)}  ·  {run.DescribeProgress()}";
        if (game is not null && tracker.CurrentCap(game) is { } cap)
            summary += $"\nLevel cap {cap.TopLevel}, set by {cap.Name}";

        IReadOnlyList<ReportRow> rows = tab switch
        {
            TrackerTab.Pokemon => [.. run.Pokemon.OrderBy(p => p.IsDead).ThenBy(p => p.IsAway).Select(p => DescribePokemon(p, data))],
            TrackerTab.Encounters => DescribeAreas(run, game?.Area, data, list, showSpecial, hideGifts),
            _ => [.. run.Rules.Notes is { } notes ? new[] { new ReportRow(new ReportLine("Your own rules"), notes) } : [],
                .. Enumerable.Reverse(run.Events).Select(e => new ReportRow(new ReportLine(e.Text, ToneOf(e.Kind)),
                e.Time.ToLocalTime().ToString("d MMM, HH:mm", CultureInfo.CurrentCulture)))],
        };
        string? note = tab != TrackerTab.Encounters || rows.Count > 0 ? null
            : list == EncounterList.Visited ? "Areas appear here once you have been to them."
            : "No encounters yet. They count from when you have your first Poke Balls.";
        return new TrackerReport(new ReportLine(summary, run.HasFailed ? Tone.Bad : Tone.Normal), note, rows);
    }

    private static Tone ToneOf(RunEventKind kind) => kind switch
    {
        RunEventKind.Died or RunEventKind.RunFailed or RunEventKind.WhitedOut or RunEventKind.RuleBroken => Tone.Bad,
        RunEventKind.Missed or RunEventKind.EncounterSkipped or RunEventKind.RulesChanged or RunEventKind.RunContinued => Tone.Warning,
        RunEventKind.Caught or RunEventKind.BadgeEarned or RunEventKind.RunCompleted => Tone.Good,
        _ => Tone.Normal,
    };

    private static ReportRow DescribePokemon(TrackedPokemon pokemon, GameData data)
    {
        string species = data.SpeciesName(pokemon.Species);
        string title = pokemon.Nickname.Equals(species, StringComparison.OrdinalIgnoreCase) ? species : $"{pokemon.Nickname} ({species})";
        if (pokemon.Level > 0)
            title += $", level {pokemon.Level}";
        if (pokemon.IsShiny)
            title += " ★";

        string from = pokemon.Origin switch
        {
            PokemonOrigin.Caught => $"Caught at {data.AreaName(pokemon.Area)}",
            PokemonOrigin.ShinyClause => $"Shiny, caught at {data.AreaName(pokemon.Area)}",
            PokemonOrigin.RuleBreak => $"Extra catch at {data.AreaName(pokemon.Area)}, against the rules",
            PokemonOrigin.Received => $"Received at {data.AreaName(pokemon.Area)}",
            _ => "Owned before tracking began",
        };
        if (pokemon.IsDead)
        {
            from = pokemon.DeathArea is { } area ? $"Died at {data.AreaName(area)}" : "Marked as dead";
            if (pokemon.CauseOfDeath is { } cause)
                from += $" {cause}";
            else if (pokemon.KilledBySpecies is { } killer)
                from += $" against {data.SpeciesName(killer)}";
        }
        else if (pokemon.IsAway)
        {
            from += "\nNot in your party or PC any more";
        }
        Tone tone = pokemon.IsDead ? Tone.Bad : pokemon.IsAway ? Tone.Muted : pokemon.Origin == PokemonOrigin.RuleBreak ? Tone.Warning : Tone.Normal;
        return new ReportRow(new ReportLine(title, tone), from, PokemonKey: pokemon.Key, Sprite: new SpriteKey(pokemon.Species, IsShiny: pokemon.IsShiny));
    }

    private static IReadOnlyList<ReportRow> DescribeAreas(NuzlockeRun run, int? here, GameData data, EncounterList list, bool showSpecial, bool hideGifts)
    {
        Dictionary<int, AreaEncounters> guide = list == EncounterList.Hidden ? []
            : data.Encounters.Where(a => list == EncounterList.All || run.VisitedAreas.Contains(a.Area))
                .Where(a => a.Wild.Count > 0 || (showSpecial && a.Special.Count > 0))
                .ToDictionary(a => a.Area);

        // Where you are now comes first, then the game's own order, which roughly follows the story.
        IEnumerable<int> areas = guide.Keys.Union(run.Encounters.Select(e => e.Area)).OrderBy(a => a != here).ThenBy(a => a < 0).ThenBy(a => a);
        return [.. areas.Select(area => DescribeArea(area, guide.GetValueOrDefault(area), run, data, area == here, showSpecial, hideGifts))];
    }

    internal static ReportRow DescribeArea(int area, AreaEncounters? guide, NuzlockeRun run, GameData data, bool isHere, bool showSpecial, bool hideGifts)
    {
        Encounter? used = run.EncounterIn(area);
        string status = used is null ? guide!.Wild.Count > 0 ? "No encounter yet" : "Gifts and one-offs only"
            : string.Join('\n', run.Encounters.Where(e => e.Area == area).Select(Describe));
        if (used is not null && run.EncountersLeftIn(area) is > 0 and int left)
            status += $"\n{left} more to meet here";
        Tone tone = used?.Status switch
        {
            EncounterStatus.Caught => Tone.Good,
            EncounterStatus.Missed => Tone.Warning,
            _ => Tone.Normal,
        };

        List<ReportLine> lines = [];
        foreach (IGrouping<EncounterMethod, WildPokemon> method in guide?.Wild.GroupBy(w => w.Method) ?? [])
        {
            lines.Add(new ReportLine(MethodName(method.Key), Tone.Good, StartsGroup: true));
            foreach (WildPokemon wild in method)
            {
                string levels = wild.MinLevel == wild.MaxLevel ? $"level {wild.MinLevel}" : $"level {wild.MinLevel} to {wild.MaxLevel}";
                AddSpecies(wild.Species, $"{levels}, {wild.Chance}%", wild.Note);
            }
        }
        if (showSpecial && guide?.Special.Count > 0)
        {
            lines.Add(new ReportLine("Gifts, trades and one-offs", Tone.Good, StartsGroup: true));
            foreach (SpecialPokemon special in guide.Special)
            {
                if (hideGifts && special.Kind != SpecialKind.OneOff && !IsReceived(special))
                {
                    lines.Add(new ReportLine(special.Kind switch
                    {
                        SpecialKind.Starter => $"Starter  ·  level {special.Level}",
                        SpecialKind.Gift => $"Gift Pokemon  ·  level {special.Level}",
                        SpecialKind.Egg => "Egg",
                        _ => $"Trade  ·  for {Wanted(special)}",
                    }));
                    AddNote(special.Note);
                    continue;
                }
                AddSpecies(special.Species, special.Kind switch
                {
                    SpecialKind.Starter => $"starter, level {special.Level}",
                    SpecialKind.Gift => $"gift, level {special.Level}",
                    SpecialKind.Egg => "from an egg",
                    SpecialKind.Trade => $"trade for {Wanted(special)}",
                    _ => $"one-off battle, level {special.Level}",
                }, special.Note);
            }
        }

        string name = data.AreaName(area);
        return new ReportRow(new ReportLine(name, tone), status, Area: area, AreaName: name,
            HasEncounter: used is not null, Sprite: used is null ? null : new SpriteKey(used.Species, IsShiny: used.IsShiny), IsHere: isHere) { Lines = lines };

        string Describe(Encounter encounter) => $"{encounter.Status switch
        {
            EncounterStatus.Caught => "Caught",
            EncounterStatus.Missed => "Missed",
            _ => "In battle",
        }}: {data.SpeciesName(encounter.Species)}, level {encounter.Level}";

        void AddSpecies(int species, string detail, string? note)
        {
            bool owned = run.Owns(species, data);
            lines.Add(new ReportLine($"{data.SpeciesName(species)}  ·  {detail}{(owned ? "  ·  duplicate" : "")}", owned ? Tone.Muted : Tone.Normal, Sprite: new SpriteKey(species)));
            AddNote(note);
        }

        string Wanted(SpecialPokemon trade) => trade.WantedSpecies != 0 ? data.SpeciesName(trade.WantedSpecies) : "one of yours";

        void AddNote(string? note)
        {
            if (note is not null)
                lines.Add(new ReportLine(note, Tone.Muted, IsSmall: true));
        }

        // An egg joins the run where it hatches, and a starter where tracking begins, so those can be anywhere.
        bool IsReceived(SpecialPokemon special) => run.Pokemon.Exists(p => p.Origin is PokemonOrigin.Received or PokemonOrigin.BeforeTracking
            && (p.Area == area || special.Kind is SpecialKind.Egg or SpecialKind.Starter) && data.SameEvolutionLine(p.Species, special.Species));
    }

    private static string MethodName(EncounterMethod method) => method switch
    {
        EncounterMethod.Walking => "Walking",
        EncounterMethod.WalkingAtNight => "Walking at night",
        EncounterMethod.WalkingInMorning => "Walking in the morning",
        EncounterMethod.WalkingInSwarm => "Walking during a swarm",
        EncounterMethod.WalkingOnSomeDays => "Walking, on some days",
        EncounterMethod.WalkingWithRadio => "Walking with the radio on",
        EncounterMethod.PokeRadar => "With the Poké Radar",
        EncounterMethod.HoneyTree => "Honey on a tree",
        EncounterMethod.Surfing => "Surfing",
        EncounterMethod.RockSmash => "Rock Smash",
        EncounterMethod.Headbutt => "Headbutting trees",
        EncounterMethod.BugContest => "Bug-Catching Contest",
        EncounterMethod.OldRod => "Old Rod",
        EncounterMethod.GoodRod => "Good Rod",
        EncounterMethod.SuperRod => "Super Rod",
        EncounterMethod.DarkGrass => "Walking in dark grass",
        EncounterMethod.ShakingSpot => "Shaking grass, dust or shadows",
        EncounterMethod.SurfingOnRipples => "Surfing on rippling water",
        EncounterMethod.HiddenGrotto => "In a hidden grotto",
        EncounterMethod.Raid => "In a raid den",
        EncounterMethod.FishingInRipples => "Fishing in rippling water",
        _ => "Any rod",
    };
}
