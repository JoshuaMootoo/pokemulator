using Pokemulator.Core.Games;

namespace Pokemulator.Core.Reports;

/// <summary>One Pokemon's details in words. The table of stats is left to each app to lay out.</summary>
public static class SheetReport
{
    public static string Title(PokemonSheet sheet)
    {
        string name = sheet.Pokemon.Nickname.Equals(sheet.Species, StringComparison.OrdinalIgnoreCase)
            ? sheet.Species : $"{sheet.Pokemon.Nickname} ({sheet.Species})";
        string gender = sheet.Gender switch { Gender.Male => " ♂", Gender.Female => " ♀", _ => "" };
        return $"{name}{gender}{(sheet.Pokemon.IsShiny ? " ★" : "")}";
    }

    public static IEnumerable<ReportLine> Header(PokemonSheet sheet)
    {
        string health = sheet.InParty ? $"  ·  {sheet.Pokemon.Hp} of {sheet.Pokemon.MaxHp} HP" : "  ·  in the PC";
        yield return new ReportLine($"Level {sheet.Level}  ·  {string.Join(" / ", sheet.Types)}{health}");
        if (sheet.Status is { } status)
            yield return new ReportLine(status, Tone.Warning);
        if (sheet.Ability is { } ability)
        {
            yield return new ReportLine($"Ability: {ability}", StartsGroup: true);
            yield return new ReportLine(sheet.AbilityDescription ?? "", Tone.Muted, IsSmall: true);
        }

        string? nature = sheet.Nature;
        if (sheet.Stats.FirstOrDefault(s => s.Nature > 0) is { } up && sheet.Stats.FirstOrDefault(s => s.Nature < 0) is { } down)
            nature += $" (more {up.Name}, less {down.Name})";
        if (nature is not null)
            yield return new ReportLine($"Nature: {nature}", StartsGroup: true);
        if (sheet.CanHoldItems)
            yield return new ReportLine($"Holding: {sheet.HeldItem ?? "nothing"}");
        if (sheet.ExperienceToNextLevel is { } experience)
            yield return new ReportLine($"{experience:N0} experience to level {sheet.Level + 1}");
        if (sheet.Friendship is { } friendship)
            yield return new ReportLine($"Friendship: {friendship} of 255");
        if (sheet.Met is { } met)
            yield return new ReportLine(met);
    }

    public static IEnumerable<ReportLine> Moves(PokemonSheet sheet)
    {
        foreach (MoveLine move in sheet.Moves)
        {
            string power = move.Power switch { 0 => "", 1 => "  ·  power varies", _ => $"  ·  power {move.Power}" };
            string accuracy = move.Accuracy == 0 ? "" : $"  ·  {move.Accuracy}% accurate";
            yield return new ReportLine($"{move.Name}  ·  PP {move.Pp}/{move.MaxPp}", move.Pp == 0 ? Tone.Bad : Tone.Normal, StartsGroup: true);
            yield return new ReportLine($"{move.Type}, {move.Category.ToString().ToLowerInvariant()}{power}{accuracy}", Tone.Muted, IsSmall: true);
            if (move.Description.Length > 0)
                yield return new ReportLine(move.Description, Tone.Muted, IsSmall: true);
        }
        if (sheet.NextMove is { } next)
            yield return new ReportLine($"Next: {next.Name} at level {next.Level}", StartsGroup: true);
    }
}
