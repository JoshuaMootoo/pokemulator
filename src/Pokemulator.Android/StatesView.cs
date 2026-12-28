using Android.Content;
using Android.Graphics;
using Android.Views;
using Java.Nio;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Android;

/// <summary>The save state slots, with a picture of each.</summary>
internal sealed class StatesView : ScrollView
{
    private readonly SaveStates _states;
    private readonly int _gameWidth;
    private readonly int _gameHeight;
    private readonly LinearLayout _rows;

    public StatesView(Context context, GameSession session) : base(context)
    {
        _states = session.States;
        _gameWidth = session.Width;
        _gameHeight = session.Height;
        _rows = new LinearLayout(context) { Orientation = Orientation.Vertical };
        int pad = context.Dp(12);
        _rows.SetPadding(pad, pad, pad, pad);
        AddView(_rows);
        Refresh();
    }

    /// <summary>Raised with a slot, and whether it already holds a state.</summary>
    public event Action<int, bool>? SaveClicked;
    public event Action<int>? LoadClicked;

    public void Refresh()
    {
        _rows.RemoveAllViews();
        for (int slot = 1; slot <= SaveStates.Count; slot++)
            AddSlot(slot, $"Slot {slot}");
        if (_states.Read(SaveStates.UndoSlot) is not null)
            AddSlot(SaveStates.UndoSlot, "Before your last load");
    }

    private void AddSlot(int slot, string title)
    {
        Context context = Context!;
        SaveStateInfo? info = _states.Read(slot);
        var row = new LinearLayout(context) { Background = Ui.Rounded(context, Ui.Raised) };
        row.SetGravity(GravityFlags.CenterVertical);
        int pad = context.Dp(8);
        row.SetPadding(pad, pad, pad, pad);

        var picture = new ImageView(context) { Background = Ui.Rounded(context, Ui.Background, 2) };
        picture.SetScaleType(ImageView.ScaleType.FitCenter);
        if (info is not null)
            picture.SetImageBitmap(ReadPicture(slot));
        row.AddView(picture, new LinearLayout.LayoutParams(context.Dp(96), context.Dp(64)));

        var details = new LinearLayout(context) { Orientation = Orientation.Vertical };
        details.SetPadding(context.Dp(10), 0, 0, 0);
        details.AddView(Ui.Label(context, title, 14, bold: true));
        details.AddView(Ui.Label(context, info is null ? "Empty"
            : $"{info.SavedAt.ToLocalTime():d MMM, HH:mm}\n{info.Summary}".TrimEnd(), 12, Ui.Muted));
        var buttons = new LinearLayout(context);
        if (slot != SaveStates.UndoSlot)
            AddButton("Save", Ui.Text, () => SaveClicked?.Invoke(slot, info is not null));
        if (info is not null)
            AddButton(slot == SaveStates.UndoSlot ? "Undo load" : "Load", Ui.Good, () => LoadClicked?.Invoke(slot));
        details.AddView(buttons);
        row.AddView(details, Ui.Linear(0, Ui.Wrap, 1));
        _rows.AddView(row, Ui.Linear(Ui.Fill, Ui.Wrap, 0, context.Dp(3)));

        void AddButton(string text, Color color, Action clicked)
        {
            Button button = Ui.Button(context, text, clicked);
            button.SetTextColor(color);
            button.Background = Ui.Rounded(context, Ui.Panel);
            buttons.AddView(button, Ui.Linear(0, context.Dp(40), 1, context.Dp(3)));
        }
    }

    private Bitmap? ReadPicture(int slot)
    {
        try
        {
            Bitmap bitmap = Bitmap.CreateBitmap(_gameWidth, _gameHeight, Bitmap.Config.Argb8888!)!;
            bitmap.CopyPixelsFromBuffer(ByteBuffer.Wrap(_states.ReadPicture(slot))!);
            return bitmap;
        }
        catch (IOException)
        {
            return null; // The slot still loads without its picture.
        }
    }
}
