using Android.Content;
using Android.Views;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Android;

/// <summary>Tick boxes for a run's rules, grouped by whether the game enforces them.</summary>
internal sealed class RulesView : LinearLayout
{
    private static readonly NuzlockeRules Classic = new();
    private static readonly NuzlockeRules Hardcore = new() { LevelCap = true, NoBattleItems = true, SetMode = true };

    private readonly CheckBox _dead, _oneCatch, _dupes, _shiny, _cap, _items, _set, _nicknames, _gifts, _rewind;

    public RulesView(Context context, NuzlockeRules rules, IReadOnlyList<string> unavailable) : base(context)
    {
        Orientation = Orientation.Vertical;
        var presets = new LinearLayout(context);
        presets.AddView(Ui.Button(context, "Classic", () => Show(Classic)), Ui.Linear(0, context.Dp(40), 1, context.Dp(3)));
        presets.AddView(Ui.Button(context, "Hardcore", () => Show(Hardcore)), Ui.Linear(0, context.Dp(40), 1, context.Dp(3)));
        AddView(presets);

        AddHeading("The game enforces these");
        _dead = AddCheck("Fainted Pokemon stay fainted");
        _oneCatch = AddCheck("One catch per area. Poke Balls stop working after it");
        _cap = AddCheck("Level cap. No experience past the next boss's strongest Pokemon");
        _items = AddCheck("No items in battle, except Poke Balls");
        _set = AddCheck("Set mode. No free switch after beating a Pokemon");

        if (unavailable.Count > 0)
            AddView(Ui.Label(context, $"This copy of the game cannot be made to enforce some rules, so keeping them is up to you: {string.Join(", ", unavailable)}.", 13, Ui.Muted));

        AddHeading("Clauses");
        _dupes = AddCheck("Duplicates do not use up an area");
        _shiny = AddCheck("Shinies can always be caught");

        AddHeading("The tracker points out if you break these");
        _nicknames = AddCheck("Nickname everything");
        _gifts = AddCheck("No gifts, trades or eggs after your starter");

        AddHeading("Save states");
        _rewind = AddCheck("Loading one also rewinds the tracker");
        Show(rules);
    }

    public NuzlockeRules Rules => new()
    {
        DeadStayDead = _dead.Checked,
        OneCatchPerArea = _oneCatch.Checked,
        LevelCap = _cap.Checked,
        NoBattleItems = _items.Checked,
        SetMode = _set.Checked,
        DupesClause = _dupes.Checked,
        ShinyClause = _shiny.Checked,
        Nicknames = _nicknames.Checked,
        NoGifts = _gifts.Checked,
        RewindWithStates = _rewind.Checked,
    };

    private void Show(NuzlockeRules rules)
    {
        _dead.Checked = rules.DeadStayDead;
        _oneCatch.Checked = rules.OneCatchPerArea;
        _cap.Checked = rules.LevelCap;
        _items.Checked = rules.NoBattleItems;
        _set.Checked = rules.SetMode;
        _dupes.Checked = rules.DupesClause;
        _shiny.Checked = rules.ShinyClause;
        _nicknames.Checked = rules.Nicknames;
        _gifts.Checked = rules.NoGifts;
        _rewind.Checked = rules.RewindWithStates;
    }

    private void AddHeading(string text) =>
        AddView(Ui.Label(Context!, text, 14, Ui.Good, bold: true), Ui.Linear(Ui.Wrap, Ui.Wrap, 0, Context!.Dp(6)));

    private CheckBox AddCheck(string text)
    {
        var check = new CheckBox(Context) { Text = text };
        check.SetTextColor(Ui.Text);
        AddView(check);
        return check;
    }
}
