using Android.Content;
using Android.Views;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

/// <summary>The party as a list with arrows to reorder it. The way in when the party strip is not on screen.</summary>
internal sealed class PartyView : ScrollView
{
    private readonly LinearLayout _rows;

    public PartyView(Context context) : base(context)
    {
        _rows = new LinearLayout(context) { Orientation = Orientation.Vertical };
        int pad = context.Dp(12);
        _rows.SetPadding(pad, pad, pad, pad);
        AddView(_rows);
    }

    public event Action<PartyMember>? Tapped;
    public event Action<PartyMember, PartyMember>? Swapped;

    public void Show(IReadOnlyList<PartyMember> party)
    {
        Context context = Context!;
        _rows.RemoveAllViews();
        for (int i = 0; i < party.Count; i++)
        {
            PartyMember member = party[i];
            var row = new LinearLayout(context);
            string detail = member.IsEgg ? "" : member.IsDead ? "  ·  dead" : $"  ·  level {member.Level}, {member.Hp}/{member.MaxHp} HP";
            Button name = Ui.Button(context, member.Name + detail, () => Tapped?.Invoke(member));
            name.Gravity = GravityFlags.CenterVertical | GravityFlags.Start;
            if (member.IsDead)
                name.SetTextColor(Ui.Bad);
            row.AddView(name, Ui.Linear(0, context.Dp(48), 1, context.Dp(2)));
            AddArrow(row, "▲", member, i > 0 ? party[i - 1] : null);
            AddArrow(row, "▼", member, i < party.Count - 1 ? party[i + 1] : null);
            _rows.AddView(row, Ui.Linear(Ui.Fill, Ui.Wrap));
        }
    }

    private void AddArrow(LinearLayout row, string arrow, PartyMember member, PartyMember? other)
    {
        Button button = Ui.Button(Context!, arrow, () => Swapped?.Invoke(member, other!));
        button.ContentDescription = $"Move {member.Name} {(arrow == "▲" ? "up" : "down")}";
        button.Enabled = other is not null;
        button.Alpha = other is null ? 0.3f : 1;
        row.AddView(button, Ui.Linear(Context!.Dp(48), Context!.Dp(48), 0, Context!.Dp(2)));
    }
}
