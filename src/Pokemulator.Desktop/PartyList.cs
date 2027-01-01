using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Pokemulator.Core.Games;
using Pokemulator.Core.Look;
using Pokemulator.Core.Reports;

namespace Pokemulator.Desktop;

/// <summary>Your party with a picture of each. Click one for its details, drag it onto another to swap them, or click an empty place to fill it from a box.</summary>
internal sealed class PartyList : Control
{
    private const int Slots = PartyMember.Most, Columns = 2, Rows = Slots / Columns;
    private const double Gap = 6;

    private readonly Sprites _sprites;
    private IReadOnlyList<PartyMember> _party = [];
    private string? _heldKey;
    private bool _pressedEmpty;
    private Point _pointer;
    private Vector _grab;

    public PartyList(Sprites sprites)
    {
        _sprites = sprites;
        Cursor = new Cursor(StandardCursorType.Hand);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    public event Action<PartyMember>? Clicked;
    public event Action<PartyMember, PartyMember>? Swapped;
    public event Action? EmptyClicked;

    public void Show(IReadOnlyList<PartyMember> party)
    {
        if (_party.SequenceEqual(party))
            return;
        _party = party;
        AutomationProperties.SetName(this, string.Join(", ", party.Select(p => p.Spoken)));
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); // Lets the mouse reach the whole of it.
        int target = _heldKey is null ? -1 : SlotAt(_pointer);
        for (int i = 0; i < _party.Count && i < Slots; i++)
            DrawMember(context, PlaceOf(i), _party[i], isLit: _party[i].Key == _heldKey || i == target);
        for (int i = _party.Count; i < Slots && _party.Count > 0; i++)
        {
            Rect at = PlaceOf(i);
            FormattedText text = Fit(i == _party.Count ? "+ From a box" : "+", 14, Ui.Muted, at.Width - 8);
            context.DrawText(text, new Point(at.Center.X - text.Width / 2, at.Center.Y - text.Height / 2));
        }
        int held = _party.ToList().FindIndex(p => p.Key == _heldKey);
        if (held >= 0 && held != target)
            DrawMember(context, PlaceOf(held).WithX(_pointer.X + _grab.X).WithY(_pointer.Y + _grab.Y), _party[held], isLit: true);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        _pointer = e.GetPosition(this);
        int under = SlotAt(_pointer);
        _pressedEmpty = IsEmpty(under);
        if (under < 0 || under >= _party.Count)
            return;
        _heldKey = _party[under].Key;
        _grab = PlaceOf(under).Position - _pointer;
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_heldKey is null)
            return;
        _pointer = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        // By key, because the party can change while one is held.
        PartyMember? held = _party.FirstOrDefault(p => p.Key == _heldKey);
        int under = SlotAt(e.GetPosition(this));
        bool empty = _pressedEmpty && IsEmpty(under);
        (_heldKey, _pressedEmpty) = (null, false);
        InvalidateVisual();
        if (empty)
            EmptyClicked?.Invoke();
        if (held is null || under < 0 || under >= _party.Count)
            return;
        if (held == _party[under])
            Clicked?.Invoke(held);
        else
            Swapped?.Invoke(held, _party[under]);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _heldKey = null;
        InvalidateVisual();
    }

    /// <summary>False before there is a party at all, as there are no boxes then either.</summary>
    private bool IsEmpty(int slot) => _party.Count > 0 && slot >= _party.Count && slot < Slots;

    private Rect PlaceOf(int slot)
    {
        double width = (Bounds.Width - Gap * (Columns - 1)) / Columns, height = (Bounds.Height - Gap * (Rows - 1)) / Rows;
        return new Rect(slot % Columns * (width + Gap), slot / Columns * (height + Gap), width, height);
    }

    /// <summary>The nearest one, or -1 away from them all.</summary>
    private int SlotAt(Point point) =>
        new Rect(Bounds.Size).Contains(point) ? Enumerable.Range(0, Slots).MinBy(i => Point.Distance(PlaceOf(i).Center, point)) : -1;

    private void DrawMember(DrawingContext context, Rect at, PartyMember member, bool isLit)
    {
        context.DrawRectangle(Ui.BrushOf(isLit ? Ui.Look.Track : Ui.Look.Row), null, at, Ui.Corner, Ui.Corner);
        double picture = Math.Min(at.Height - 6, at.Width * 0.48);
        SpriteImage.Draw(context, _sprites.Front(member.Sprite, member.IsDead), new Rect(at.X + 4, at.Center.Y - picture / 2, picture, picture));

        double left = at.X + picture + 12, width = at.Right - left - 8, middle = at.Center.Y;
        FormattedText name = Fit(member.Name, 14, member.IsDead ? Ui.Bad : Ui.Text, width);
        if (member.IsEgg)
        {
            context.DrawText(name, new Point(left, middle - name.Height / 2));
            return;
        }
        FormattedText level = Fit(member.IsDead ? "Dead" : $"Level {member.Level}", 12, member.IsDead ? Ui.Bad : member.AtLevelCap ? Ui.Warning : Ui.Muted, width);
        FormattedText hp = Fit($"{member.Hp} / {member.MaxHp} HP", 12, Ui.Muted, width);
        const double bar = 7, progressBar = 4, space = 4;
        double bars = member.LevelProgress is null ? bar : bar + 1 + progressBar;
        double top = middle - (name.Height + level.Height + hp.Height + bars + space * 2) / 2;
        context.DrawText(name, new Point(left, top));
        context.DrawText(level, new Point(left, top += name.Height));
        if (member.Condition.Label() is { } label)
        {
            FormattedText condition = Fit(label, 10, Brushes.White, 30);
            var badge = new Rect(left + width - condition.Width - 8, top + 1, condition.Width + 8, level.Height - 2);
            context.DrawRectangle(Ui.BrushOf(MenuColours.Behind(member.Condition)), null, badge, 3, 3);
            context.DrawText(condition, new Point(badge.X + 4, badge.Center.Y - condition.Height / 2));
        }
        double health = member.MaxHp > 0 ? Math.Clamp((double)member.Hp / member.MaxHp, 0, 1) : 0;
        top += level.Height + space;
        context.FillRectangle(Ui.BrushOf(Ui.Look.Track), new Rect(left, top, width, bar));
        context.FillRectangle(Ui.BrushOf(Ui.Look.Health(health)), new Rect(left, top, width * health, bar));
        if (member.LevelProgress is { } progress)
        {
            context.FillRectangle(Ui.BrushOf(Ui.Look.Track), new Rect(left, top + bar + 1, width, progressBar));
            context.FillRectangle(Ui.BrushOf(Ui.Look.Experience), new Rect(left, top + bar + 1, width * progress, progressBar));
        }
        context.DrawText(hp, new Point(left, top + bars + space));
    }

    private static FormattedText Fit(string text, double size, IBrush colour, double width)
    {
        var fitted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Ui.Plain), size * Ui.FontScale(title: false), colour);
        if (fitted.Width > width)
            fitted.SetFontSize(size * Ui.FontScale(title: false) * width / fitted.Width);
        return fitted;
    }
}
