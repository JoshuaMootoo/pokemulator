using Android.Content;
using Android.Graphics;
using Android.Views;

namespace Pokemulator.Android;

internal sealed record PartyMember(string Key, string Name, int Level, int Hp, int MaxHp, bool IsDead, bool IsEgg, bool AtLevelCap);

/// <summary>Your party at a glance, in a row or a column. Tap one for its details, or drag it onto another to swap them.</summary>
internal sealed class PartyStrip(Context context, bool vertical) : View(context)
{
    private const int Slots = 6;

    private readonly Paint _paint = new(PaintFlags.AntiAlias) { TextAlign = Paint.Align.Center };
    private IReadOnlyList<PartyMember> _party = [];
    private string? _touchedKey;
    private float _drag;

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
        if (e is null || !Enabled)
            return false;
        PartyMember? under = MemberAt((vertical ? e.GetY() : e.GetX()));
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _touchedKey = under?.Key;
                _drag = (vertical ? e.GetY() : e.GetX());
                break;
            case MotionEventActions.Move:
                _drag = (vertical ? e.GetY() : e.GetX());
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
        PartyMember? target = _touchedKey is null ? null : MemberAt(_drag);
        for (int i = 0; i < Slots; i++)
        {
            PartyMember? member = i < _party.Count ? _party[i] : null;
            bool held = member is not null && member.Key == _touchedKey;
            DrawSlot(canvas, SlotStart(i), member, held || (member is not null && member == target));
        }
        if (_touchedKey is not null && target?.Key != _touchedKey && _party.FirstOrDefault(p => p.Key == _touchedKey) is { } dragged)
            DrawSlot(canvas, _drag - SlotLength / 2, dragged, highlighted: true);
    }

    private float Gap => Context!.Dp(4);
    private float SlotLength => ((vertical ? Height : Width) - Gap * (Slots + 1)) / Slots;
    private float SlotStart(int slot) => Gap + slot * (SlotLength + Gap);

    private PartyMember? MemberAt(float along)
    {
        int slot = (int)MathF.Floor((along - Gap / 2) / (SlotLength + Gap));
        return slot >= 0 && slot < _party.Count ? _party[slot] : null;
    }

    private void DrawSlot(Canvas canvas, float start, PartyMember? member, bool highlighted)
    {
        if (vertical)
            DrawRow(canvas, start, member, highlighted);
        else
            DrawColumn(canvas, start, member, highlighted);
    }

    private void DrawColumn(Canvas canvas, float left, PartyMember? member, bool highlighted)
    {
        float gap = Gap, slot = SlotLength, centre = left + slot / 2, corner = Context!.Dp(6);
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

        DrawHealth(canvas, member, left + gap, Height * 0.74f, widest, highlighted);
    }

    /// <summary>With room to spare beside the name, this one has the HP in numbers too.</summary>
    private void DrawRow(Canvas canvas, float top, PartyMember? member, bool highlighted)
    {
        float gap = Gap, height = SlotLength, left = gap, right = Width - gap, corner = Context!.Dp(6), pad = gap * 2;
        _paint.Color = highlighted ? Ui.Raised : Ui.Panel;
        canvas.DrawRoundRect(left, top, right, top + height, corner, corner, _paint);
        if (member is null)
            return;

        float upper = Math.Min(Context!.Dp(13), height * 0.32f), lower = Math.Min(Context!.Dp(11), height * 0.27f);
        _paint.TextSize = lower;
        string level = member.IsEgg ? "" : $"Lv {member.Level}";
        float levelWidth = _paint.MeasureText(level);
        _paint.Color = member.AtLevelCap ? Ui.Warning : Ui.Muted;
        _paint.TextAlign = Paint.Align.Right;
        canvas.DrawText(level, right - pad, top + height * 0.38f, _paint);

        _paint.TextAlign = Paint.Align.Left;
        _paint.Color = member.IsDead ? Ui.Bad : Ui.Text;
        _paint.TextSize = upper;
        float room = right - left - pad * 3 - levelWidth, width = _paint.MeasureText(member.Name);
        if (width > room)
            _paint.TextSize *= room / width;
        canvas.DrawText(member.Name, left + pad, top + height * 0.38f, _paint);
        if (!member.IsEgg)
        {
            _paint.TextSize = lower;
            _paint.Color = member.IsDead ? Ui.Bad : Ui.Muted;
            canvas.DrawText(member.IsDead ? "Dead" : $"{member.Hp} / {member.MaxHp} HP", left + pad, top + height * 0.7f, _paint);
            DrawHealth(canvas, member, left + pad, top + height * 0.82f, right - left - pad * 2, highlighted);
        }
        _paint.TextAlign = Paint.Align.Center;
    }

    private void DrawHealth(Canvas canvas, PartyMember member, float barLeft, float barTop, float widest, bool highlighted)
    {
        float health = member.MaxHp > 0 ? Math.Clamp((float)member.Hp / member.MaxHp, 0, 1) : 0, barBottom = barTop + Context!.Dp(4);
        _paint.Color = highlighted ? Ui.Panel : Ui.Raised;
        canvas.DrawRect(barLeft, barTop, barLeft + widest, barBottom, _paint);
        _paint.Color = health > 0.5f ? Ui.Good : health > 0.2f ? Ui.Warning : Ui.Bad;
        canvas.DrawRect(barLeft, barTop, barLeft + widest * health, barBottom, _paint);
    }
}
