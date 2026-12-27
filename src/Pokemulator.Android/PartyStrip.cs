using Android.Content;
using Android.Graphics;
using Android.Views;

namespace Pokemulator.Android;

internal sealed record PartyMember(string Key, string Name, int Level, int Hp, int MaxHp, bool IsDead, bool IsEgg, bool AtLevelCap);

/// <summary>Your party at a glance, under the game. Tap one for its details, or drag it onto another to swap them.</summary>
internal sealed class PartyStrip(Context context) : View(context)
{
    private const int Slots = 6;

    private readonly Paint _paint = new(PaintFlags.AntiAlias) { TextAlign = Paint.Align.Center };
    private IReadOnlyList<PartyMember> _party = [];
    private string? _touchedKey;
    private float _dragX;

    public event Action<PartyMember>? Tapped;
    public event Action<PartyMember, PartyMember>? Swapped;

    public void Show(IReadOnlyList<PartyMember> party)
    {
        if (_party.SequenceEqual(party))
            return;
        _party = party;
        ContentDescription = string.Join(", ", party.Select(p => $"{p.Name} level {p.Level}{(p.IsDead ? " dead" : $" {p.Hp} of {p.MaxHp} HP")}"));
        Invalidate();
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null)
            return false;
        PartyMember? under = MemberAt(e.GetX());
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _touchedKey = under?.Key;
                _dragX = e.GetX();
                break;
            case MotionEventActions.Move:
                _dragX = e.GetX();
                break;
            case MotionEventActions.Up:
                // By key, because the party can change under the finger.
                PartyMember? touched = _party.FirstOrDefault(p => p.Key == _touchedKey);
                _touchedKey = null;
                if (touched is not null && under is not null)
                {
                    if (touched == under)
                        Tapped?.Invoke(touched);
                    else
                        Swapped?.Invoke(touched, under);
                }
                break;
            case MotionEventActions.Cancel:
                _touchedKey = null;
                break;
        }
        Invalidate();
        return true;
    }

    protected override void OnDraw(Canvas canvas)
    {
        PartyMember? target = _touchedKey is null ? null : MemberAt(_dragX);
        for (int i = 0; i < Slots; i++)
        {
            PartyMember? member = i < _party.Count ? _party[i] : null;
            bool held = member is not null && member.Key == _touchedKey;
            DrawSlot(canvas, SlotLeft(i), member, held || (member is not null && member == target));
        }
        if (_touchedKey is not null && target?.Key != _touchedKey && _party.FirstOrDefault(p => p.Key == _touchedKey) is { } dragged)
            DrawSlot(canvas, _dragX - SlotWidth / 2, dragged, highlighted: true);
    }

    private float Gap => Context!.Dp(4);
    private float SlotWidth => (Width - Gap * (Slots + 1)) / Slots;
    private float SlotLeft(int slot) => Gap + slot * (SlotWidth + Gap);

    private PartyMember? MemberAt(float x)
    {
        int slot = (int)MathF.Floor((x - Gap / 2) / (SlotWidth + Gap));
        return slot >= 0 && slot < _party.Count ? _party[slot] : null;
    }

    private void DrawSlot(Canvas canvas, float left, PartyMember? member, bool highlighted)
    {
        float gap = Gap, slot = SlotWidth, centre = left + slot / 2, corner = Context!.Dp(6);
        _paint.Color = highlighted ? Ui.Raised : Ui.Panel;
        canvas.DrawRoundRect(left, gap, left + slot, Height - gap, corner, corner, _paint);
        if (member is null)
            return;

        _paint.Color = member.IsDead ? Ui.Bad : Ui.Text;
        _paint.TextSize = Context!.Dp(11);
        float widest = slot - gap * 2, width = _paint.MeasureText(member.Name);
        if (width > widest)
            _paint.TextSize *= widest / width;
        canvas.DrawText(member.Name, centre, Height * 0.38f, _paint);
        if (member.IsEgg)
            return;

        _paint.Color = member.IsDead ? Ui.Bad : member.AtLevelCap ? Ui.Warning : Ui.Muted;
        _paint.TextSize = Context!.Dp(10);
        canvas.DrawText(member.IsDead ? "Dead" : $"Lv {member.Level}", centre, Height * 0.62f, _paint);

        float health = member.MaxHp > 0 ? Math.Clamp((float)member.Hp / member.MaxHp, 0, 1) : 0;
        float barLeft = left + gap, barTop = Height * 0.74f, barBottom = barTop + Context!.Dp(4);
        _paint.Color = highlighted ? Ui.Panel : Ui.Raised;
        canvas.DrawRect(barLeft, barTop, barLeft + widest, barBottom, _paint);
        _paint.Color = health > 0.5f ? Ui.Good : health > 0.2f ? Ui.Warning : Ui.Bad;
        canvas.DrawRect(barLeft, barTop, barLeft + widest * health, barBottom, _paint);
    }
}
