using Android.Content;
using Android.Graphics;
using Android.Views;
using Pokemulator.Core.Games;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

/// <summary>The party as a list with arrows to reorder it. The way in when the party is not on screen.</summary>
internal sealed class PartyView : ScrollView
{
    private readonly LinearLayout _rows;
    private readonly Sprites _sprites;

    public PartyView(Context context, Sprites sprites) : base(context)
    {
        _sprites = sprites;
        AddView(_rows = Ui.Column(context));
    }

    public event Action<PartyMember>? Tapped;
    public event Action<PartyMember, PartyMember>? Swapped;
    public event Action? EmptyTapped;

    public void Show(IReadOnlyList<PartyMember> party)
    {
        Context context = Context!;
        _rows.RemoveAllViews();
        for (int i = 0; i < party.Count; i++)
        {
            PartyMember member = party[i];
            LinearLayout row = Ui.Row(context);
            string detail = member.IsEgg ? "" : member.IsDead ? "Dead" : $"Level {member.Level}, {member.Hp}/{member.MaxHp} HP{(member.Condition.Name() is { } condition ? $", {condition.ToLowerInvariant()}" : "")}";
            row.AddView(PokemonRow.Create(context, _sprites.Icon(member.Sprite), member.Name, detail, member.IsDead, () => Tapped?.Invoke(member)),
                Ui.Linear(0, context.Dp(52), 1));
            AddArrow(row, "up", ["...k...", "..kkk..", ".kkkkk.", "kkkkkkk"], member, i > 0 ? party[i - 1] : null);
            AddArrow(row, "down", ["kkkkkkk", ".kkkkk.", "..kkk..", "...k..."], member, i < party.Count - 1 ? party[i + 1] : null);
            _rows.AddView(row, Ui.Below(i == 0 ? 0 : context.Dp(5)));
        }
        if (party.Count < PartyMember.Most)
            _rows.AddView(Ui.Button(context, "Move one from a box", () => EmptyTapped?.Invoke()), Ui.Below(context.Dp(8), context.Dp(46)));
    }

    private void AddArrow(LinearLayout row, string direction, string[] arrow, PartyMember member, PartyMember? other)
    {
        ImageButton button = Ui.DrawnButton(Context!, arrow, $"Move {member.Name} {direction}", () => Swapped?.Invoke(member, other!), ButtonKind.Row);
        button.Enabled = other is not null;
        button.Alpha = other is null ? 0.3f : 1;
        LinearLayout.LayoutParams layout = Ui.Linear(Context!.Dp(46), Context!.Dp(52));
        layout.LeftMargin = Context!.Dp(4);
        row.AddView(button, layout);
    }
}

/// <summary>A Pokemon as a line that can be tapped.</summary>
internal static class PokemonRow
{
    public static LinearLayout Create(Context context, Bitmap? picture, string name, string detail, bool isDead, Action? clicked)
    {
        LinearLayout row = Ui.Row(context);
        row.Background = Ui.Pressable(context, ButtonKind.Row);
        row.SetPadding(context.Dp(6), 0, context.Dp(6), 0);
        row.AddView(new SpriteView(context, picture, isDead), Ui.Linear(context.Dp(38), context.Dp(38)));
        LinearLayout text = Ui.Column(context);
        text.AddView(Ui.OneLine(Ui.Label(context, name, 14, isDead ? Ui.Bad : Ui.Text)));
        if (detail.Length > 0)
            text.AddView(Ui.OneLine(Ui.Label(context, detail, 12, isDead ? Ui.Bad : Ui.Muted)));
        LinearLayout.LayoutParams beside = Ui.Linear(0, Ui.Wrap, 1);
        beside.LeftMargin = context.Dp(8);
        row.AddView(text, beside);
        if (clicked is not null)
            row.Click += (_, _) => clicked();
        return row;
    }
}
