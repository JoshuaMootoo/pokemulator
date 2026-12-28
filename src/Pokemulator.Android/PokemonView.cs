using Android.Content;
using Android.Graphics;
using Android.Views;
using Pokemulator.Core.Games;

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

        AddHeader(sheet);
        AddStats(sheet);
        AddMoves(sheet);
    }

    public static string Title(PokemonSheet sheet)
    {
        string name = sheet.Pokemon.Nickname.Equals(sheet.Species, StringComparison.OrdinalIgnoreCase)
            ? sheet.Species : $"{sheet.Pokemon.Nickname} ({sheet.Species})";
        string gender = sheet.Gender switch { Gender.Male => " ♂", Gender.Female => " ♀", _ => "" };
        return $"{name}{gender}{(sheet.Pokemon.IsShiny ? " ★" : "")}";
    }

    private void AddHeader(PokemonSheet sheet)
    {
        string health = sheet.InParty ? $"  ·  {sheet.Pokemon.Hp} of {sheet.Pokemon.MaxHp} HP" : "  ·  in the PC";
        AddLine($"Level {sheet.Level}  ·  {string.Join(" / ", sheet.Types)}{health}", 15, Ui.Text);
        if (sheet.Status is { } status)
            AddLine(status, 14, Ui.Warning);
        if (sheet.Ability is { } ability)
        {
            AddLine($"Ability: {ability}", 14, Ui.Text, above: 8);
            AddLine(sheet.AbilityDescription ?? "", 12, Ui.Muted);
        }

        string? nature = sheet.Nature;
        if (sheet.Stats.FirstOrDefault(s => s.Nature > 0) is { } up && sheet.Stats.FirstOrDefault(s => s.Nature < 0) is { } down)
            nature += $" (more {up.Name}, less {down.Name})";
        if (nature is not null)
            AddLine($"Nature: {nature}", 14, Ui.Text, above: 8);
        if (sheet.CanHoldItems)
            AddLine($"Holding: {sheet.HeldItem ?? "nothing"}", 14, Ui.Text);
        if (sheet.ExperienceToNextLevel is { } experience)
            AddLine($"{experience:N0} experience to level {sheet.Level + 1}", 14, Ui.Text);
        if (sheet.Friendship is { } friendship)
            AddLine($"Friendship: {friendship} of 255", 14, Ui.Text);
        if (sheet.Met is { } met)
            AddLine(met, 14, Ui.Text);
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

    private void AddMoves(PokemonSheet sheet)
    {
        AddLine("Moves", 15, Ui.Good, above: 14, bold: true);
        foreach (MoveLine move in sheet.Moves)
        {
            string power = move.Power switch { 0 => "", 1 => "  ·  power varies", _ => $"  ·  power {move.Power}" };
            string accuracy = move.Accuracy == 0 ? "" : $"  ·  {move.Accuracy}% accurate";
            AddLine($"{move.Name}  ·  PP {move.Pp}/{move.MaxPp}", 14, move.Pp == 0 ? Ui.Bad : Ui.Text, above: 6);
            AddLine($"{move.Type}, {move.Category.ToString().ToLowerInvariant()}{power}{accuracy}", 12, Ui.Muted);
            if (move.Description.Length > 0)
                AddLine(move.Description, 12, Ui.Muted);
        }
        if (sheet.NextMove is { } next)
            AddLine($"Next: {next.Name} at level {next.Level}", 14, Ui.Text, above: 10);
    }

    private void AddLine(string text, float size, Color color, int above = 0, bool bold = false)
    {
        LinearLayout.LayoutParams layout = Ui.Linear(Ui.Fill, Ui.Wrap);
        layout.TopMargin = Context!.Dp(above);
        _content.AddView(Ui.Label(Context!, text, size, color, bold), layout);
    }
}
