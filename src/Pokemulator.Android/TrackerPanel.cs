using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Pokemulator.Core.Emerald;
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
    private Tab _tab = Tab.Pokemon;

    public TrackerPanel(Context context, GameSession session) : base(context)
    {
        _session = session;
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
                AddNote("This game plays normally, but tracking only supports Pokemon Emerald (USA), including randomised copies.");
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
            switch (_tab)
            {
                case Tab.Pokemon:
                    foreach (TrackedPokemon pokemon in run.Pokemon.OrderBy(p => p.IsDead))
                        AddPokemon(pokemon, data);
                    break;
                case Tab.Encounters:
                    if (run.Encounters.Count == 0)
                        AddNote("No encounters yet. They count from when you have your first Poke Balls.");
                    foreach (Encounter encounter in Enumerable.Reverse(run.Encounters))
                        AddEncounter(encounter, data);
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
        RunEventKind.Missed or RunEventKind.EncounterSkipped => Ui.Warning,
        RunEventKind.Caught or RunEventKind.BadgeEarned => Ui.Good,
        _ => Ui.Text,
    };

    private void AddPokemon(TrackedPokemon pokemon, EmeraldData data)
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
        bool dead = pokemon.IsDead;
        AddRow(title, from, color, () => Confirm(
            dead ? $"Mark {pokemon.Nickname} as alive?" : $"Mark {pokemon.Nickname} as dead?",
            dead ? "Mark alive" : "Mark dead",
            () => _session.Synchronized(() => _session.Tracker!.SetDead(key, !dead))));
    }

    private void AddEncounter(Encounter encounter, EmeraldData data)
    {
        (string status, Color color) = encounter.Status switch
        {
            EncounterStatus.Caught => ("Caught", Ui.Good),
            EncounterStatus.Missed => ("Missed", Ui.Warning),
            _ => ("In battle", Ui.Text),
        };
        string area = data.AreaName(encounter.Area);
        int areaId = encounter.Area;
        AddRow(area, $"{status}: {data.SpeciesName(encounter.Species)}, level {encounter.Level}", color, () => Confirm(
            $"Clear the encounter for {area}? The next wild Pokemon there will count as the first.",
            "Clear",
            () => _session.Synchronized(() => _session.Tracker!.ClearEncounter(areaId))));
    }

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

    private void AddRow(string title, string detail, Color color, Action? clicked = null)
    {
        var row = new LinearLayout(Context!) { Orientation = Orientation.Vertical, Background = Ui.Rounded(Context!, Ui.Raised) };
        int pad = Context!.Dp(10);
        row.SetPadding(pad, pad, pad, pad);
        row.AddView(Ui.Label(Context!, title, 14, color));
        row.AddView(Ui.Label(Context!, detail, 12, Ui.Muted));
        if (clicked is not null)
            row.Click += (_, _) => clicked();
        _rows.AddView(row, Ui.Linear(Ui.Fill, Ui.Wrap, 0, Context!.Dp(3)));
    }
}
