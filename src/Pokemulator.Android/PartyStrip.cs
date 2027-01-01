using Android.Content;
using Android.Graphics;
using Android.Views;
using Pokemulator.Core.Games;
using Pokemulator.Core.Look;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

/// <summary>
/// Your party at a glance: two rows of three, one row where there is little height, or a column beside the game. Tap one for
/// its details, drag it onto another to swap them, or tap an empty place to fill it from a box.
/// </summary>
internal sealed class PartyStrip : View
{
    private const int Slots = PartyMember.Most, ConditionHeight = 11;

    private readonly bool _isColumn;
    private readonly Func<PartyMember, Bitmap?> _pictureOf;
    private readonly Paint _paint = new(PaintFlags.AntiAlias);
    private IReadOnlyList<PartyMember> _party = [];
    private string? _touchedKey;
    private bool _touchedEmpty;
    private float _dragX, _dragY, _grabX, _grabY;

    public PartyStrip(Context context, bool isColumn, Func<PartyMember, Bitmap?> pictureOf) : base(context)
    {
        (_isColumn, _pictureOf) = (isColumn, pictureOf);
        Background = new FrameDrawable(context);
        _paint.SetTypeface(Ui.Plain);
    }

    public event Action<PartyMember>? Tapped;
    public event Action<PartyMember, PartyMember>? Swapped;
    public event Action? EmptyTapped;

    public void Show(IReadOnlyList<PartyMember> party)
    {
        if (_party.SequenceEqual(party))
            return;
        _party = party;
        ContentDescription = string.Join(", ", party.Select(p => p.Spoken));
        Invalidate();
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null || !Enabled)
            return false;
        float x = e.GetX(), y = e.GetY();
        int under = SlotAt(x, y);
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _touchedKey = under < _party.Count && under >= 0 ? _party[under].Key : null;
                _touchedEmpty = IsEmpty(under);
                if (_touchedKey is not null)
                {
                    RectF slot = PlaceOf(under);
                    (_grabX, _grabY) = (slot.Left - x, slot.Top - y);
                }
                (_dragX, _dragY) = (x, y);
                break;
            case MotionEventActions.Move:
                (_dragX, _dragY) = (x, y);
                break;
            case MotionEventActions.Up:
                // By key, because the party can change under the finger.
                PartyMember? touched = _party.FirstOrDefault(p => p.Key == _touchedKey);
                bool empty = _touchedEmpty && IsEmpty(under);
                (_touchedKey, _touchedEmpty) = (null, false);
                if (empty)
                    EmptyTapped?.Invoke();
                else if (touched is not null && under >= 0 && under < _party.Count)
                {
                    if (touched == _party[under])
                        Tapped?.Invoke(touched);
                    else
                        Swapped?.Invoke(touched, _party[under]);
                }
                break;
            case MotionEventActions.Cancel:
                (_touchedKey, _touchedEmpty) = (null, false);
                break;
        }
        Invalidate();
        return true;
    }

    protected override void OnDraw(Canvas canvas)
    {
        int target = _touchedKey is null ? -1 : SlotAt(_dragX, _dragY);
        for (int i = 0; i < _party.Count && i < Slots; i++)
            DrawMember(canvas, PlaceOf(i), _party[i], isLit: _party[i].Key == _touchedKey || i == target);
        for (int i = _party.Count; i < Slots && _party.Count > 0; i++)
            DrawEmpty(canvas, PlaceOf(i), saysWhat: i == _party.Count && Columns < Slots);
        if (_touchedKey is null || _party.ToList().FindIndex(p => p.Key == _touchedKey) is not (>= 0 and var held) || held == target)
            return;
        RectF place = PlaceOf(held);
        place.OffsetTo(_dragX + _grabX, _dragY + _grabY);
        DrawMember(canvas, place, _party[held], isLit: true);
    }

    /// <summary>False before there is a party at all, as there are no boxes then either.</summary>
    private bool IsEmpty(int slot) => _party.Count > 0 && slot >= _party.Count && slot < Slots;

    private int Columns
    {
        get
        {
            const int least = 28; // For a name with a bar under it.
            if (!_isColumn)
                return Height > Context!.Dp(80) ? Slots / 2 : Slots;
            return PlaceOf(0, columns: 1).Height() < Context!.Dp(least) ? 2 : 1;
        }
    }

    private RectF PlaceOf(int slot) => PlaceOf(slot, Columns);

    private RectF PlaceOf(int slot, int columns)
    {
        int rows = Slots / columns;
        float edge = Context!.Dp(columns == Slots ? 9 : 11), gap = Context!.Dp(columns == Slots ? 2 : 5);
        float width = (Width - edge * 2 - gap * (columns - 1)) / columns, height = (Height - edge * 2 - gap * (rows - 1)) / rows;
        float left = edge + slot % columns * (width + gap), top = edge + slot / columns * (height + gap);
        return new RectF(left, top, left + width, top + height);
    }

    /// <summary>The nearest one.</summary>
    private int SlotAt(float x, float y)
    {
        if (x < 0 || y < 0 || x > Width || y > Height)
            return -1;
        return Enumerable.Range(0, Slots).MinBy(i => Math.Abs(PlaceOf(i).CenterX() - x) + Math.Abs(PlaceOf(i).CenterY() - y));
    }

    private void DrawEmpty(Canvas canvas, RectF at, bool saysWhat) =>
        Write(canvas, saysWhat ? "+ From a box" : "+", at.CenterX(), at.CenterY() + Context!.Dp(5), 13, Ui.Muted, at.Width(), Paint.Align.Center!);

    private void DrawMember(Canvas canvas, RectF at, PartyMember member, bool isLit)
    {
        if (isLit)
        {
            _paint.Color = Ui.Shade(Ui.Look.Row);
            canvas.DrawRoundRect(at, Context!.Dp(Ui.Corner), Context!.Dp(Ui.Corner), _paint);
        }
        Color level = member.IsDead ? Ui.Bad : member.AtLevelCap ? Ui.Warning : Ui.Muted;
        Color name = member.IsDead ? Ui.Bad : Ui.Text;
        float dp = Context!.Dp(100) / 100f;
        int columns = Columns;
        if (columns == Slots)
        {
            // Hardly any room: the picture with the name and bars under it.
            float size = at.Height() - 17.5f * dp;
            SpriteDrawing.Draw(canvas, _pictureOf(member), at.CenterX() - size / 2, at.Top, size, member.IsDead);
            Write(canvas, member.Name, at.CenterX(), at.Bottom - 8.5f * dp, 10, name, at.Width(), Paint.Align.Center!);
            if (!member.IsEgg)
                DrawBars(canvas, member, at.Left + 2 * dp, at.Bottom - 7 * dp, at.Width() - 4 * dp, 2.5f * dp, 2 * dp);
            DrawCondition(canvas, member, at.Right - 2 * dp, at.Top + size - ConditionHeight * dp);
            return;
        }

        float picture = Math.Min(at.Height(), columns == 1 ? 72 * dp : at.Width() * 0.36f);
        SpriteDrawing.Draw(canvas, _pictureOf(member), at.Left, at.CenterY() - picture / 2, picture, member.IsDead);
        float left = at.Left + picture + (columns == 1 ? 8 : 5) * dp, width = at.Right - left, middle = at.CenterY();
        string levelText = member.IsDead ? "Dead" : $"Lv {member.Level}";
        if (member.IsEgg)
        {
            Write(canvas, member.Name, left, middle + 5 * dp, columns == 1 ? 14 : 12, name, width);
            return;
        }
        if (columns == 1)
        {
            bool saysHp = at.Height() >= 46 * dp;
            float line = middle - (saysHp ? 7 : 1) * dp;
            float levelWidth = Write(canvas, levelText, at.Right, line, 12, level, width / 2, Paint.Align.Right!);
            levelWidth += DrawCondition(canvas, member, at.Right - levelWidth - 5 * dp, line - 10 * dp);
            Write(canvas, member.Name, left, line, 14, name, width - levelWidth - 6 * dp);
            DrawBars(canvas, member, left, line + 7 * dp, width, 5 * dp, 3 * dp);
            if (saysHp)
                Write(canvas, $"{member.Hp} / {member.MaxHp} HP", left, middle + 22 * dp, 12, Ui.Muted, width);
            return;
        }
        Write(canvas, member.Name, left, middle - 5 * dp, 12, name, width);
        DrawCondition(canvas, member, at.Left + picture, at.CenterY() + picture / 2 - ConditionHeight * dp);
        Write(canvas, member.IsDead ? levelText : $"{levelText}  {member.Hp}/{member.MaxHp}", left, middle + 9 * dp, 10.5f, level, width);
        DrawBars(canvas, member, left, middle + 13 * dp, width, 4 * dp, 2.5f * dp);
    }

    /// <summary>Makes the text smaller where it does not fit. Returns how wide it is.</summary>
    /// <param name="y">Where the letters stand.</param>
    private float Write(Canvas canvas, string text, float x, float y, float size, Color color, float room, Paint.Align? align = null)
    {
        _paint.Color = color;
        _paint.TextAlign = align ?? Paint.Align.Left;
        _paint.TextSize = Context!.Dp(size * 10) / 10f * Ui.FontScale(title: false);
        float width = _paint.MeasureText(text);
        if (width > room)
        {
            _paint.TextSize *= room / width;
            width = room;
        }
        canvas.DrawText(text, x, y, _paint);
        return width;
    }

    /// <summary>Three letters on a coloured label. Returns how much room it takes, which is none for a healthy one.</summary>
    private float DrawCondition(Canvas canvas, PartyMember member, float right, float top)
    {
        if (member.Condition.Label() is not { } label)
            return 0;
        float dp = Context!.Dp(100) / 100f, width = 24 * dp;
        _paint.Color = Ui.Shade(MenuColours.Behind(member.Condition));
        canvas.DrawRoundRect(right - width, top, right, top + ConditionHeight * dp, 2 * dp, 2 * dp, _paint);
        Write(canvas, label, right - width / 2, top + 8.5f * dp, 9, Color.White, width - 3 * dp, Paint.Align.Center!);
        return width + 5 * dp;
    }

    /// <summary>HP, with how far it is to the next level right under it.</summary>
    private void DrawBars(Canvas canvas, PartyMember member, float left, float top, float width, float height, float progressHeight)
    {
        float health = member.MaxHp > 0 ? Math.Clamp((float)member.Hp / member.MaxHp, 0, 1) : 0;
        DrawBar(canvas, health, Ui.Look.Health(health), left, top, width, height);
        if (member.LevelProgress is { } progress)
            DrawBar(canvas, (float)progress, Ui.Look.Experience, left, top + height + Context!.Dp(1), width, progressHeight);
    }

    private void DrawBar(Canvas canvas, float share, uint colour, float left, float top, float width, float height)
    {
        _paint.Color = Ui.Shade(Ui.Look.Track);
        canvas.DrawRect(left, top, left + width, top + height, _paint);
        _paint.Color = Ui.Shade(colour);
        canvas.DrawRect(left, top, left + width * share, top + height, _paint);
    }
}
