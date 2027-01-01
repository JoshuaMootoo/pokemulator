using Android.Content;
using Android.Views;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

/// <summary>The party and one PC box, to move Pokemon between them, or only the box to pick one from.</summary>
internal sealed class BoxesView : ScrollView
{
    private readonly BoxScreen _screen;
    private readonly Sprites _sprites;
    private readonly LinearLayout _rows;
    private readonly bool _showsParty;

    public BoxesView(Context context, BoxScreen screen, Sprites sprites, bool showsParty = true) : base(context)
    {
        (_screen, _sprites, _showsParty) = (screen, sprites, showsParty);
        AddView(_rows = Ui.Column(context));
        Show();
    }

    public event Action<BoxScreen.Entry>? Tapped;

    public void Show()
    {
        Context context = Context!;
        _rows.RemoveAllViews();
        if (_showsParty)
        {
            _rows.AddView(Ui.Heading(context, "Your party"));
            AddEntries(_screen.Party);
        }

        LinearLayout header = Ui.Row(context);
        TextView title = Ui.Heading(context, _screen.Title);
        title.Gravity = GravityFlags.Center;
        header.AddView(Turn(["...k", "..kk", ".kkk", "kkkk", ".kkk", "..kk", "...k"], "Previous box", -1), Ui.Linear(context.Dp(48), context.Dp(44)));
        header.AddView(title, Ui.Linear(0, Ui.Wrap, 1));
        header.AddView(Turn(Core.Look.PixelArt.Cursor, "Next box", 1), Ui.Linear(context.Dp(48), context.Dp(44)));
        _rows.AddView(header, Ui.Below(context.Dp(_showsParty ? 10 : 0)));
        if (_screen.Note is { } note)
            _rows.AddView(Ui.Label(context, note, 13, Ui.Muted));
        if (_screen.Boxed.Count == 0)
            _rows.AddView(Ui.Label(context, "This box is empty.", 13, Ui.Muted));
        AddEntries(_screen.Boxed);
    }

    private ImageButton Turn(IReadOnlyList<string> arrow, string description, int by) => Ui.DrawnButton(Context!, arrow, description, () =>
    {
        _screen.Turn(by);
        Show();
    }, ButtonKind.Slot);

    /// <summary>Two to a row, so that a full box is not too long.</summary>
    private void AddEntries(IReadOnlyList<BoxScreen.Entry> entries)
    {
        Context context = Context!;
        foreach (BoxScreen.Entry[] pair in entries.Chunk(2))
        {
            var row = new LinearLayout(context);
            foreach (BoxScreen.Entry entry in pair)
            {
                string detail = entry.IsEgg ? "" : entry.IsDead ? "Dead" : $"Level {entry.Level}";
                row.AddView(PokemonRow.Create(context, _sprites.Icon(entry.Sprite), entry.Name, detail, entry.IsDead, () => Tapped?.Invoke(entry)),
                    Ui.Linear(0, context.Dp(50), 1, context.Dp(2)));
            }
            if (pair.Length == 1)
                row.AddView(new View(context), Ui.Linear(0, 1, 1, context.Dp(2)));
            _rows.AddView(row, Ui.Linear(Ui.Fill, Ui.Wrap));
        }
    }
}
