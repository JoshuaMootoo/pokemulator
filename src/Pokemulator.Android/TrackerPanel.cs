using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Pokemulator.Core.Games;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Android;

/// <summary>The full Nuzlocke record: Pokemon, encounters and history.</summary>
internal sealed class TrackerPanel : LinearLayout
{
    private enum Tab { Pokemon, Encounters, History }

    private readonly GameSession _session;
    private readonly LinearLayout _tabs;
    private readonly LinearLayout _rows;
    private readonly TextView _summary;
    private readonly Preferences _preferences;
    private readonly HashSet<int> _open = [];
    private Tab _tab = Tab.Pokemon;

    public TrackerPanel(Context context, GameSession session, Preferences preferences) : base(context)
    {
        _session = session;
        _preferences = preferences;
        Orientation = Orientation.Vertical;
        SetBackgroundColor(Ui.Panel);
        int pad = context.Dp(12);
        SetPadding(pad, pad, pad, 0);
        Clickable = true; // Keeps touches from falling through to the buttons underneath.

        _summary = Ui.Label(context, "", 15, bold: true);
        AddView(_summary);
        _tabs = new LinearLayout(context);
        AddView(_tabs, Ui.Linear(Ui.Fill, Ui.Wrap));
        _rows = new LinearLayout(context) { Orientation = Orientation.Vertical };
        var scroll = new ScrollView(context);
        scroll.AddView(_rows);
        AddView(scroll, Ui.Linear(Ui.Fill, 0, 1));
        Refresh();
    }

    /// <summary>Raised with the key of a Pokemon the player tapped.</summary>
    public event Action<string>? PokemonTapped;

    public void Refresh()
    {
        _tabs.RemoveAllViews();
        foreach (Tab tab in Enum.GetValues<Tab>())
        {
            Button button = Ui.Button(Context!, tab.ToString(), () => { _tab = tab; Refresh(); });
            button.SetTextColor(tab == _tab ? Ui.Good : Ui.Muted);
            _tabs.AddView(button, Ui.Linear(0, Context!.Dp(40), 1, Context!.Dp(4)));
        }

        _rows.RemoveAllViews();
        _session.Synchronized(() =>
        {
            if (_session.Tracker is not { } tracker || _session.Data is not { } data)
            {
                _summary.Text = "Tracking is off";
                AddNote("This game plays normally, but tracking only supports the English versions of the main Pokemon games from Red and Blue to Emerald, including randomised copies, and Pokemon Unbound.");
                return;
            }
            if (tracker.Run is not { } run)
            {
                _summary.Text = "Waiting for your first Pokemon";
                AddNote("Tracking starts by itself once you are walking around with a Pokemon.");
                return;
            }

            _summary.Text = $"{(run.HasFailed ? "Run over" : run.PlayerName)}  ·  {run.Badges} {(run.Badges == 1 ? "badge" : "badges")}  ·  {run.DeathCount} dead";
            _summary.SetTextColor(run.HasFailed ? Ui.Bad : Ui.Text);
            if (_session.Latest is { } game && tracker.CurrentCap(game) is { } cap)
                _summary.Text += $"\nLevel cap {cap.TopLevel}, set by {cap.Name}";
            switch (_tab)
            {
                case Tab.Pokemon:
                    foreach (TrackedPokemon pokemon in run.Pokemon.OrderBy(p => p.IsDead))
                        AddPokemon(pokemon, data);
                    break;
                case Tab.Encounters:
                    AddEncounters(run, data);
                    break;
                case Tab.History:
                    foreach (RunEvent entry in Enumerable.Reverse(run.Events))
                        AddRow(entry.Text, entry.Time.ToLocalTime().ToString("d MMM, HH:mm"), ColorFor(entry.Kind));
                    break;
            }
        });
    }

    public static Color ColorFor(RunEventKind kind) => kind switch
    {
        RunEventKind.Died or RunEventKind.RunFailed or RunEventKind.RuleBroken => Ui.Bad,
        RunEventKind.Missed or RunEventKind.EncounterSkipped or RunEventKind.RulesChanged => Ui.Warning,
        RunEventKind.Caught or RunEventKind.BadgeEarned => Ui.Good,
        _ => Ui.Text,
    };

    private void AddPokemon(TrackedPokemon pokemon, GameData data)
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
            if (pokemon.KilledBySpecies is { } killer)
                from += $" against {data.SpeciesName(killer)}";
        }

        Color color = pokemon.IsDead ? Ui.Bad : pokemon.Origin == PokemonOrigin.RuleBreak ? Ui.Warning : Ui.Text;
        string key = pokemon.Key;
        AddRow(title, from, color, () => PokemonTapped?.Invoke(key));
    }

    private void AddEncounters(NuzlockeRun run, GameData data)
    {
        int? here = _session.Latest?.Area;
        EncounterList list = _preferences.Encounters;
        Dictionary<int, AreaEncounters> guide = list == EncounterList.Hidden ? []
            : data.Encounters.Where(a => list == EncounterList.All || run.VisitedAreas.Contains(a.Area))
                .Where(a => a.Wild.Count > 0 || (_preferences.ShowSpecial && a.Special.Count > 0))
                .ToDictionary(a => a.Area);

        // Where you are now comes first, then the game's own order, which roughly follows the story.
        int[] areas = [.. guide.Keys.Union(run.Encounters.Select(e => e.Area)).OrderBy(a => a != here).ThenBy(a => a < 0).ThenBy(a => a)];
        if (areas.Length == 0)
        {
            AddNote(list == EncounterList.Visited ? "Areas appear here once you have been to them."
                : "No encounters yet. They count from when you have your first Poke Balls.");
            return;
        }
        foreach (int area in areas)
            AddArea(area, guide.GetValueOrDefault(area), run, data, area == here);
    }

    private void AddArea(int area, AreaEncounters? guide, NuzlockeRun run, GameData data, bool isHere)
    {
        Encounter? used = run.EncounterIn(area);
        (string status, Color color) = used?.Status switch
        {
            EncounterStatus.Caught => ($"Caught: {Describe(used)}", Ui.Good),
            EncounterStatus.Missed => ($"Missed: {Describe(used)}", Ui.Warning),
            EncounterStatus.InProgress => ($"In battle: {Describe(used)}", Ui.Text),
            _ => guide!.Wild.Count > 0 ? ("No encounter yet", Ui.Text) : ("Gifts and one-offs only", Ui.Text),
        };
        bool open = _open.Contains(area);
        LinearLayout row = AddRow($"{(open ? "▾" : "▸")} {data.AreaName(area)}{(isHere ? "  ·  you are here" : "")}", status, color, () =>
        {
            if (!_open.Remove(area))
                _open.Add(area);
            Refresh();
        });
        if (!open)
            return;

        foreach (IGrouping<EncounterMethod, WildPokemon> method in guide?.Wild.GroupBy(w => w.Method) ?? [])
        {
            AddDetail(row, MethodName(method.Key), Ui.Good, 8);
            foreach (WildPokemon wild in method)
            {
                string levels = wild.MinLevel == wild.MaxLevel ? $"level {wild.MinLevel}" : $"level {wild.MinLevel} to {wild.MaxLevel}";
                AddSpecies(row, wild.Species, $"{levels}, {wild.Chance}%", wild.Note, run, data);
            }
        }
        if (_preferences.ShowSpecial && guide?.Special.Count > 0)
        {
            AddDetail(row, "Gifts, trades and one-offs", Ui.Good, 8);
            foreach (SpecialPokemon special in guide.Special)
            {
                string how = special.Kind switch
                {
                    SpecialKind.Starter => $"starter, level {special.Level}",
                    SpecialKind.Gift => $"gift, level {special.Level}",
                    SpecialKind.Egg => "from an egg",
                    SpecialKind.Trade => $"trade for {data.SpeciesName(special.WantedSpecies)}",
                    _ => $"one-off battle, level {special.Level}",
                };
                AddSpecies(row, special.Species, how, special.Note, run, data);
            }
        }
        if (used is not null)
        {
            Button clear = Ui.Button(Context!, "Clear this encounter", () => Confirm(
                $"Clear the encounter for {data.AreaName(area)}? The next wild Pokemon there will count as the first.",
                "Clear",
                () => _session.Synchronized(() => _session.Tracker!.ClearEncounter(area))));
            clear.Background = Ui.Rounded(Context!, Ui.Panel);
            row.AddView(clear, Ui.Linear(Ui.Fill, Context!.Dp(40), 0, Context!.Dp(6)));
        }

        string Describe(Encounter encounter) => $"{data.SpeciesName(encounter.Species)}, level {encounter.Level}";
    }

    private void AddSpecies(LinearLayout row, int species, string detail, string? note, NuzlockeRun run, GameData data)
    {
        bool owned = run.Pokemon.Exists(p => data.SameEvolutionLine(p.Species, species));
        AddDetail(row, $"{data.SpeciesName(species)}  ·  {detail}{(owned ? "  ·  duplicate" : "")}", owned ? Ui.Muted : Ui.Text, 2);
        if (note is not null)
            AddDetail(row, note, Ui.Muted, 0);
    }

    private void AddDetail(LinearLayout row, string text, Color color, int above)
    {
        LinearLayout.LayoutParams layout = Ui.Linear(Ui.Fill, Ui.Wrap);
        layout.TopMargin = Context!.Dp(above);
        row.AddView(Ui.Label(Context!, text, 13, color), layout);
    }

    private static string MethodName(EncounterMethod method) => method switch
    {
        EncounterMethod.Walking => "Walking",
        EncounterMethod.WalkingAtNight => "Walking at night",
        EncounterMethod.WalkingInMorning => "Walking in the morning",
        EncounterMethod.WalkingInSwarm => "Walking during a swarm",
        EncounterMethod.Surfing => "Surfing",
        EncounterMethod.RockSmash => "Rock Smash",
        EncounterMethod.Headbutt => "Headbutting trees",
        EncounterMethod.BugContest => "Bug-Catching Contest",
        EncounterMethod.OldRod => "Old Rod",
        EncounterMethod.GoodRod => "Good Rod",
        EncounterMethod.SuperRod => "Super Rod",
        _ => "Any rod",
    };

    private void Confirm(string question, string action, Action confirmed) => new AlertDialog.Builder(Context!)
        .SetMessage(question)!
        .SetPositiveButton(action, (_, _) => { confirmed(); Refresh(); })!
        .SetNegativeButton("Cancel", (_, _) => { })!
        .Show();

    private void AddNote(string text)
    {
        TextView note = Ui.Label(Context!, text, 14, Ui.Muted);
        _rows.AddView(note, Ui.Linear(Ui.Fill, Ui.Wrap, 0, Context!.Dp(8)));
    }

    private LinearLayout AddRow(string title, string detail, Color color, Action? clicked = null)
    {
        var row = new LinearLayout(Context!) { Orientation = Orientation.Vertical, Background = Ui.Rounded(Context!, Ui.Raised) };
        int pad = Context!.Dp(10);
        row.SetPadding(pad, pad, pad, pad);
        row.AddView(Ui.Label(Context!, title, 14, color));
        row.AddView(Ui.Label(Context!, detail, 12, Ui.Muted));
        if (clicked is not null)
            row.Click += (_, _) => clicked();
        _rows.AddView(row, Ui.Linear(Ui.Fill, Ui.Wrap, 0, Context!.Dp(3)));
        return row;
    }
}
