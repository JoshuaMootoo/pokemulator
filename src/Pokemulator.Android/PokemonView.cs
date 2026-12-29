using Android.Content;
using Android.Graphics;
using Android.Views;
using Pokemulator.Core.Games;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

/// <summary>One Pokemon's stats, moves and other details.</summary>
internal sealed class PokemonView : ScrollView
{
    private readonly LinearLayout _content;

    public PokemonView(Context context, PokemonSheet sheet) : base(context)
    {
        _content = new LinearLayout(context) { Orientation = Orientation.Vertical };
        int pad = context.Dp(16);
        _content.SetPadding(pad, pad, pad, pad);
        AddView(_content);

        AddReport(SheetReport.Header(sheet));
        AddStats(sheet);
        AddLine("Moves", 15, Ui.Good, above: 14, bold: true);
        AddReport(SheetReport.Moves(sheet));
    }

    private void AddStats(PokemonSheet sheet)
    {
        AddLine("Stats", 15, Ui.Good, above: 14, bold: true);
        AddStatRow("", "Stat", sheet.UsesOldStats ? "DV" : "IV", sheet.UsesOldStats ? "Stat exp." : "EV", Ui.Muted);
        foreach (StatLine stat in sheet.Stats)
        {
            Color color = stat.Nature > 0 ? Ui.Good : stat.Nature < 0 ? Ui.Bad : Ui.Text;
            AddStatRow(stat.Name, stat.Value.ToString(), stat.Iv.ToString(), stat.Ev.ToString(), color);
        }
    }

    private void AddStatRow(string name, string value, string iv, string ev, Color color)
    {
        var row = new LinearLayout(Context!);
        row.AddView(Ui.Label(Context!, name, 14, color), Ui.Linear(0, Ui.Wrap, 2));
        foreach (string text in new[] { value, iv, ev })
        {
            TextView cell = Ui.Label(Context!, text, 14, color);
            cell.Gravity = GravityFlags.End;
            row.AddView(cell, Ui.Linear(0, Ui.Wrap, 1));
        }
        _content.AddView(row, Ui.Linear(Ui.Fill, Ui.Wrap));
    }

    private void AddReport(IEnumerable<ReportLine> lines)
    {
        foreach (ReportLine line in lines)
            AddLine(line.Text, line.IsSmall ? 12 : 14, Ui.ColorOf(line.Tone), above: line.StartsGroup ? 8 : 0);
    }

    private void AddLine(string text, float size, Color color, int above = 0, bool bold = false)
    {
        LinearLayout.LayoutParams layout = Ui.Linear(Ui.Fill, Ui.Wrap);
        layout.TopMargin = Context!.Dp(above);
        _content.AddView(Ui.Label(Context!, text, size, color, bold), layout);
    }
}
