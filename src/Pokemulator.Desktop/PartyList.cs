using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Pokemulator.Core.Reports;

namespace Pokemulator.Desktop;

/// <summary>Your party at a glance. Click one for its details, or drag it onto another to swap them.</summary>
internal sealed class PartyList : Control
{
    private const int Slots = 6;
    private const double RowHeight = 46, Gap = 4;

    private IReadOnlyList<PartyMember> _party = [];
    private string? _heldKey;
    private double _pointerY;

    public PartyList()
    {
        Height = Slots * (RowHeight + Gap) - Gap;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public event Action<PartyMember>? Clicked;
    public event Action<PartyMember, PartyMember>? Swapped;

    public void Show(IReadOnlyList<PartyMember> party)
    {
        if (_party.SequenceEqual(party))
            return;
        _party = party;
        AutomationProperties.SetName(this, string.Join(", ", party.Select(p => $"{p.Name} level {p.Level}{(p.IsDead ? " dead" : $" {p.Hp} of {p.MaxHp} HP")}")));
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        PartyMember? target = _heldKey is null ? null : MemberAt(_pointerY);
        for (int i = 0; i < Slots; i++)
        {
            PartyMember? member = i < _party.Count ? _party[i] : null;
            DrawRow(context, i * (RowHeight + Gap), member, member is not null && (member.Key == _heldKey || member == target));
        }
        if (_heldKey is not null && target?.Key != _heldKey && _party.FirstOrDefault(p => p.Key == _heldKey) is { } dragged)
            DrawRow(context, _pointerY - RowHeight / 2, dragged, highlighted: true);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        _pointerY = e.GetPosition(this).Y;
        _heldKey = MemberAt(_pointerY)?.Key;
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_heldKey is null)
            return;
        _pointerY = e.GetPosition(this).Y;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        // By key, because the party can change while one is held.
        PartyMember? held = _party.FirstOrDefault(p => p.Key == _heldKey), under = MemberAt(e.GetPosition(this).Y);
        _heldKey = null;
        InvalidateVisual();
        if (held is null || under is null || !new Rect(Bounds.Size).Contains(e.GetPosition(this)))
            return;
        if (held == under)
            Clicked?.Invoke(held);
        else
            Swapped?.Invoke(held, under);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _heldKey = null;
        InvalidateVisual();
    }

    private PartyMember? MemberAt(double y)
    {
        int slot = (int)Math.Floor((y + Gap / 2) / (RowHeight + Gap));
        return slot >= 0 && slot < _party.Count ? _party[slot] : null;
    }

    private void DrawRow(DrawingContext context, double top, PartyMember? member, bool highlighted)
    {
        const double pad = 10;
        double width = Bounds.Width;
        context.DrawRectangle(highlighted ? Ui.Raised : Ui.Panel, null, new Rect(0, top, width, RowHeight), 6, 6);
        if (member is null)
            return;

        FormattedText level = Text(member.IsEgg ? "" : $"Lv {member.Level}", 12, member.AtLevelCap ? Ui.Warning : Ui.Muted);
        context.DrawText(level, new Point(width - pad - level.Width, top + 5));
        FormattedText name = Text(member.Name, 14, member.IsDead ? Ui.Bad : Ui.Text);
        context.DrawText(name, new Point(pad, top + 4));
        if (member.IsEgg)
            return;

        FormattedText hp = Text(member.IsDead ? "Dead" : $"{member.Hp} / {member.MaxHp} HP", 11, member.IsDead ? Ui.Bad : Ui.Muted);
        context.DrawText(hp, new Point(width - pad - hp.Width, top + 25));
        double health = member.MaxHp > 0 ? Math.Clamp((double)member.Hp / member.MaxHp, 0, 1) : 0, widest = width - pad * 2 - 92;
        context.FillRectangle(highlighted ? Ui.Panel : Ui.Raised, new Rect(pad, top + 31, widest, 5));
        context.FillRectangle(health > 0.5 ? Ui.Good : health > 0.2 ? Ui.Warning : Ui.Bad, new Rect(pad, top + 31, widest * health, 5));
    }

    private FormattedText Text(string text, double size, IBrush colour) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this)), size, colour);
}
