using Android.Content;
using Android.Graphics;
using Android.Views;

namespace Pokemulator.Android;

internal sealed record PartyMember(string Name, int Level, int Hp, int MaxHp, bool IsDead);

/// <summary>Your party at a glance, under the game.</summary>
internal sealed class PartyStrip(Context context) : View(context)
{
    private const int Slots = 6;

    private readonly Paint _paint = new(PaintFlags.AntiAlias) { TextAlign = Paint.Align.Center };
    private IReadOnlyList<PartyMember> _party = [];

    public void Show(IReadOnlyList<PartyMember> party)
    {
        if (_party.SequenceEqual(party))
            return;
        _party = party;
        ContentDescription = string.Join(", ", party.Select(p => $"{p.Name} level {p.Level}{(p.IsDead ? " dead" : $" {p.Hp} of {p.MaxHp} HP")}"));
        Invalidate();
    }

    protected override void OnDraw(Canvas canvas)
    {
        float gap = Context!.Dp(4), slot = (Width - gap * (Slots + 1)) / Slots;
        float corner = Context!.Dp(6);
        for (int i = 0; i < Slots; i++)
        {
            float left = gap + i * (slot + gap), centre = left + slot / 2;
            _paint.Color = Ui.Panel;
            canvas.DrawRoundRect(left, gap, left + slot, Height - gap, corner, corner, _paint);
            if (i >= _party.Count)
                continue;

            PartyMember member = _party[i];
            _paint.Color = member.IsDead ? Ui.Bad : Ui.Text;
            _paint.TextSize = Context!.Dp(11);
            float widest = slot - gap * 2, width = _paint.MeasureText(member.Name);
            if (width > widest)
                _paint.TextSize *= widest / width;
            canvas.DrawText(member.Name, centre, Height * 0.38f, _paint);

            _paint.Color = member.IsDead ? Ui.Bad : Ui.Muted;
            _paint.TextSize = Context!.Dp(10);
            canvas.DrawText(member.IsDead ? "Dead" : $"Lv {member.Level}", centre, Height * 0.62f, _paint);

            float health = member.MaxHp > 0 ? Math.Clamp((float)member.Hp / member.MaxHp, 0, 1) : 0;
            float barLeft = left + gap, barTop = Height * 0.74f, barBottom = barTop + Context!.Dp(4);
            _paint.Color = Ui.Raised;
            canvas.DrawRect(barLeft, barTop, barLeft + widest, barBottom, _paint);
            _paint.Color = health > 0.5f ? Ui.Good : health > 0.2f ? Ui.Warning : Ui.Bad;
            canvas.DrawRect(barLeft, barTop, barLeft + widest * health, barBottom, _paint);
        }
    }
}
