using Android.Content;
using Android.Views;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

/// <summary>The party and one PC box, to move Pokemon between them.</summary>
internal sealed class BoxesView : ScrollView
{
    private readonly BoxScreen _screen;
    private readonly LinearLayout _rows;

    public BoxesView(Context context, BoxScreen screen) : base(context)
    {
        _screen = screen;
        _rows = new LinearLayout(context) { Orientation = Orientation.Vertical };
        int pad = context.Dp(12);
        _rows.SetPadding(pad, pad, pad, pad);
        AddView(_rows);
        Show();
    }

    public event Action<BoxScreen.Entry>? Tapped;

    public void Show()
    {
        Context context = Context!;
        _rows.RemoveAllViews();
        _rows.AddView(Ui.Label(context, "Your party", 14, Ui.Good, bold: true));
        AddEntries(_screen.Party);

        var header = new LinearLayout(context);
        header.SetGravity(GravityFlags.CenterVertical);
        TextView title = Ui.Label(context, _screen.Title, 14, Ui.Good, bold: true);
        title.Gravity = GravityFlags.Center;
        header.AddView(Turn("◀", "Previous box", -1), Ui.Linear(context.Dp(48), context.Dp(44)));
        header.AddView(title, Ui.Linear(0, Ui.Wrap, 1));
        header.AddView(Turn("▶", "Next box", 1), Ui.Linear(context.Dp(48), context.Dp(44)));
        _rows.AddView(header, Ui.Linear(Ui.Fill, Ui.Wrap, 0, context.Dp(6)));
        if (_screen.Note is { } note)
            _rows.AddView(Ui.Label(context, note, 13, Ui.Muted));
        if (_screen.Boxed.Count == 0)
            _rows.AddView(Ui.Label(context, "This box is empty.", 13, Ui.Muted));
        AddEntries(_screen.Boxed);
    }

    private Button Turn(string arrow, string description, int by)
    {
        Button button = Ui.Button(Context!, arrow, () =>
        {
            _screen.Turn(by);
            Show();
        });
        button.ContentDescription = description;
        return button;
    }

    /// <summary>Two to a row, so that a full box is not too long.</summary>
    private void AddEntries(IReadOnlyList<BoxScreen.Entry> entries)
    {
        Context context = Context!;
        foreach (BoxScreen.Entry[] pair in entries.Chunk(2))
        {
            var row = new LinearLayout(context);
            foreach (BoxScreen.Entry entry in pair)
            {
                Button button = Ui.Button(context, entry.Text, () => Tapped?.Invoke(entry));
                if (entry.IsDead)
                    button.SetTextColor(Ui.Bad);
                row.AddView(button, Ui.Linear(0, context.Dp(48), 1, context.Dp(2)));
            }
            if (pair.Length == 1)
                row.AddView(new View(context), Ui.Linear(0, 1, 1, context.Dp(2)));
            _rows.AddView(row, Ui.Linear(Ui.Fill, Ui.Wrap));
        }
    }
}
