using Android.Content;
using Android.Text;
using Android.Views;
using Pokemulator.Core.Games;
using Pokemulator.Core.Reports;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Android;

/// <summary>Everything there is to choose about a run's rules.</summary>
internal sealed class RulesView : LinearLayout
{
    private readonly Preferences _preferences;
    private readonly IReadOnlyList<Boss>? _bosses;
    private readonly List<Action> _refreshers = [];
    private readonly EditText _notes;
    private NuzlockeRules _rules;

    /// <param name="unavailable">Rules this copy of the game cannot be made to enforce.</param>
    /// <param name="bosses">Whose levels can be set, or null when the game is not open.</param>
    public RulesView(Context context, NuzlockeRules rules, Preferences preferences, IReadOnlyList<string> unavailable, IReadOnlyList<Boss>? bosses) : base(context)
    {
        Orientation = Orientation.Vertical;
        _rules = rules;
        _preferences = preferences;
        _bosses = bosses;

        var presets = new LinearLayout(context);
        presets.AddView(Ui.Button(context, "Use a preset", ChoosePreset), Ui.Linear(0, context.Dp(40), 1, context.Dp(3)));
        presets.AddView(Ui.Button(context, "Save as a preset", SavePreset), Ui.Linear(0, context.Dp(40), 1, context.Dp(3)));
        AddView(presets);
        if (unavailable.Count > 0)
            AddView(Ui.Label(context, $"This copy of the game cannot be made to enforce some rules, so keeping them is up to you: {string.Join(", ", unavailable)}.", 13, Ui.Muted));

        foreach ((string heading, IReadOnlyList<RuleChoice> choices) in RuleChoice.All)
        {
            AddHeading(heading);
            foreach (RuleChoice choice in choices)
                AddChoice(choice);
            if (heading == RuleChoice.Levels)
                AddBossLevels();
        }

        AddHeading("Your own rules");
        AddView(Ui.Label(context, "For anything else, such as only using one type. They are shown in the tracker's history.", 13, Ui.Muted));
        _notes = new EditText(context) { Hint = "Write them here", TextSize = 15 };
        _notes.InputType = InputTypes.ClassText | InputTypes.TextFlagMultiLine | InputTypes.TextFlagCapSentences;
        _notes.SetTextColor(Ui.Text);
        _notes.SetHintTextColor(Ui.Muted);
        AddView(_notes);
        Show(rules);
    }

    public NuzlockeRules Rules => _rules with { Notes = string.IsNullOrWhiteSpace(_notes.Text) ? null : _notes.Text!.Trim() };

    private void Show(NuzlockeRules rules)
    {
        _notes.Text = rules.Notes;
        Change(rules);
    }

    private void Change(NuzlockeRules rules)
    {
        _rules = rules;
        foreach (Action refresh in _refreshers)
            refresh();
    }

    private void AddHeading(string text) =>
        AddView(Ui.Label(Context!, text, 14, Ui.Good, bold: true), Ui.Linear(Ui.Wrap, Ui.Wrap, 0, Context!.Dp(6)));

    private void AddChoice(RuleChoice choice)
    {
        if (choice.Options.Count == 0)
        {
            var check = new CheckBox(Context) { Text = choice.Label };
            check.SetTextColor(Ui.Text);
            check.Click += (_, _) => Change(choice.With(_rules, check.Checked ? 1 : 0));
            AddView(check);
            _refreshers.Add(() =>
            {
                check.Checked = choice.Read(_rules) == 1;
                check.Visibility = choice.IsShown(_rules) ? ViewStates.Visible : ViewStates.Gone;
            });
            return;
        }

        Button button = Ui.Button(Context!, "", () => new AlertDialog.Builder(Context).SetTitle(choice.Label)!
            .SetSingleChoiceItems([.. choice.Options], choice.Read(_rules), (dialog, picked) =>
            {
                Change(choice.With(_rules, picked.Which));
                ((AlertDialog)dialog!).Dismiss();
            })!
            .SetNegativeButton("Cancel", (_, _) => { })!.Show());
        LinearLayout row = AddRow(choice.Label, button);
        _refreshers.Add(() =>
        {
            int chosen = choice.Read(_rules);
            button.Text = chosen >= 0 && chosen < choice.Options.Count ? choice.Options[chosen] : "Other";
            button.ContentDescription = $"{choice.Label}: {button.Text}";
            row.Visibility = choice.IsShown(_rules) ? ViewStates.Visible : ViewStates.Gone;
        });
    }

    private LinearLayout AddRow(string label, Button button)
    {
        var row = new LinearLayout(Context);
        row.SetGravity(GravityFlags.CenterVertical);
        LayoutParams text = Ui.Linear(0, Ui.Wrap, 1);
        text.SetMargins(Context!.Dp(6), 0, Context!.Dp(8), 0);
        row.AddView(Ui.Label(Context!, label), text);
        row.AddView(button, Ui.Linear(Context!.Dp(130), Context!.Dp(44)));
        AddView(row, Ui.Linear(Ui.Fill, Ui.Wrap, 0, Context!.Dp(3)));
        return row;
    }

    /// <summary>The names of the bosses are only known while the game is open.</summary>
    private void AddBossLevels()
    {
        if (_bosses is null)
        {
            TextView note = Ui.Label(Context!, "You chose your own level for some bosses. Open the game to change them.", 13, Ui.Muted);
            AddView(note);
            _refreshers.Add(() => note.Visibility = _rules is { LevelCap: true, OwnCaps: not null } ? ViewStates.Visible : ViewStates.Gone);
            return;
        }
        Button button = Ui.Button(Context!, "", ChooseBossLevels);
        LinearLayout row = AddRow("Your own level for each boss", button);
        _refreshers.Add(() =>
        {
            button.Text = _rules.OwnCaps is null ? "None set" : "Change";
            row.Visibility = _rules.LevelCap ? ViewStates.Visible : ViewStates.Gone;
        });
    }

    private void ChooseBossLevels()
    {
        var list = new LinearLayout(Context) { Orientation = Orientation.Vertical };
        int pad = Context!.Dp(20);
        list.SetPadding(pad, Context!.Dp(8), pad, 0);
        list.AddView(Ui.Label(Context!, "Leave one empty to use the level shown in grey.", 13, Ui.Muted));
        NuzlockeRules usual = _rules with { OwnCaps = null };
        EditText[] levels = [.. _bosses!.Select((boss, i) =>
        {
            var level = new EditText(Context)
            {
                Text = _rules.OwnCapFor(i)?.ToString(),
                Hint = usual.CapFor(i, boss.TopLevel).ToString(),
                InputType = InputTypes.ClassNumber,
                Gravity = GravityFlags.Center,
            };
            level.SetTextColor(Ui.Text);
            level.SetHintTextColor(Ui.Muted);
            level.SetFilters([new InputFilterLengthFilter(3)]);
            var row = new LinearLayout(Context);
            row.SetGravity(GravityFlags.CenterVertical);
            row.AddView(Ui.Label(Context!, $"{i + 1}. {boss.Name}", 15), Ui.Linear(0, Ui.Wrap, 1));
            row.AddView(level, Ui.Linear(Context!.Dp(80), Ui.Wrap));
            list.AddView(row);
            return level;
        })];
        var scroll = new ScrollView(Context);
        scroll.AddView(list);
        new AlertDialog.Builder(Context).SetTitle("Level cap for each boss")!.SetView(scroll)!
            .SetPositiveButton("Done", (_, _) => Change(_rules with
            {
                OwnCaps = NuzlockeRules.JoinCaps(levels.Select(l => int.TryParse(l.Text, out int level) && level > 0 ? Math.Min(level, 100) : (int?)null)),
            }))!
            .SetNegativeButton("Cancel", (_, _) => { })!.Show();
    }

    // Presets

    private void ChoosePreset()
    {
        IReadOnlyList<RulePreset> own = _preferences.Presets;
        RulePreset[] all = [.. RulePreset.BuiltIn, .. own];
        AlertDialog.Builder dialog = new AlertDialog.Builder(Context).SetTitle("Use a preset")!
            .SetItems([.. all.Select(p => p.Name)], (_, picked) => Show(all[picked.Which].Rules with { OwnCaps = _rules.OwnCaps }))!
            .SetNegativeButton("Cancel", (_, _) => { })!;
        if (own.Count > 0)
            dialog.SetNeutralButton("Delete one", (_, _) => DeletePreset(own));
        dialog.Show();
    }

    private void DeletePreset(IReadOnlyList<RulePreset> own) => new AlertDialog.Builder(Context).SetTitle("Delete a preset")!
        .SetItems([.. own.Select(p => p.Name)], (_, picked) => _preferences.Presets = [.. own.Where((_, i) => i != picked.Which)])!
        .SetNegativeButton("Cancel", (_, _) => { })!.Show();

    private void SavePreset()
    {
        var name = new EditText(Context) { Hint = "Name", InputType = InputTypes.ClassText | InputTypes.TextFlagCapSentences };
        name.SetTextColor(Ui.Text);
        name.SetHintTextColor(Ui.Muted);
        var frame = new FrameLayout(Context!);
        frame.SetPadding(Context!.Dp(20), Context!.Dp(8), Context!.Dp(20), 0);
        frame.AddView(name);
        new AlertDialog.Builder(Context).SetTitle("Save as a preset")!.SetView(frame)!
            .SetPositiveButton("Save", (_, _) =>
            {
                if (name.Text?.Trim() is { Length: > 0 } text)
                    _preferences.Presets = RulePreset.Add(_preferences.Presets, text, Rules);
            })!
            .SetNegativeButton("Cancel", (_, _) => { })!.Show();
    }
}
