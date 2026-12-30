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

    public PokemonView(Context context, PokemonSheet sheet, Bitmap? picture) : base(context)
    {
        AddView(_content = Ui.Column(context));
        if (picture is not null)
            _content.AddView(new SpriteView(context, picture), Ui.Linear(Ui.Fill, context.Dp(120)));
        AddReport(SheetReport.Header(sheet));
        AddStats(sheet);
        AddHeading("Moves");
        AddReport(SheetReport.Moves(sheet));
    }

    private void AddStats(PokemonSheet sheet)
    {
        AddHeading("Stats");
        AddStatRow("", 0, "", sheet.UsesOldStats ? "DV" : "IV", sheet.UsesOldStats ? "Stat exp." : "EV", Ui.Muted);
        int most = Math.Max(1, sheet.Stats.Max(s => s.Value));
        foreach (StatLine stat in sheet.Stats)
        {
            Color color = stat.Nature > 0 ? Ui.Good : stat.Nature < 0 ? Ui.Bad : Ui.Text;
            AddStatRow(stat.Name, (float)stat.Value / most, stat.Value.ToString(), stat.Iv.ToString(), stat.Ev.ToString(), color);
        }
    }

    private void AddStatRow(string name, float share, string value, string iv, string ev, Color color)
    {
        LinearLayout row = Ui.Row(Context!);
        row.AddView(Ui.Label(Context!, name, 14, color), Ui.Linear(0, Ui.Wrap, 1.6f));
        AddCell(value, 0.8f);
        var bar = new View(Context) { Background = share > 0 ? new BarDrawable(share, Ui.Look.Accent) : null };
        LinearLayout.LayoutParams beside = Ui.Linear(0, Context!.Dp(8), 2.2f);
        beside.LeftMargin = Context!.Dp(8);
        row.AddView(bar, beside);
        AddCell(iv, 0.8f);
        AddCell(ev, 1.2f);
        _content.AddView(row, Ui.Below(Context!.Dp(3)));

        void AddCell(string text, float weight)
        {
            TextView cell = Ui.OneLine(Ui.Label(Context!, text, 14, color));
            cell.Gravity = GravityFlags.End;
            row.AddView(cell, Ui.Linear(0, Ui.Wrap, weight));
        }
    }

    private void AddReport(IEnumerable<ReportLine> lines)
    {
        foreach (ReportLine line in lines)
            AddLine(line.Text, line.IsSmall ? 12 : 14, Ui.ColorOf(line.Tone), above: line.StartsGroup ? 8 : 0);
    }

    private void AddHeading(string text) => _content.AddView(Ui.Heading(Context!, text), Ui.Below(Context!.Dp(14)));

    private void AddLine(string text, float size, Color color, int above = 0)
    {
        LinearLayout.LayoutParams layout = Ui.Linear(Ui.Fill, Ui.Wrap);
        layout.TopMargin = Context!.Dp(above);
        _content.AddView(Ui.Label(Context!, text, size, color), layout);
    }
}
