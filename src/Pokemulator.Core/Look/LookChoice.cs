using Pokemulator.Core.Emulation;
using Pokemulator.Core.Library;

namespace Pokemulator.Core.Look;

/// <summary>How the player wants the app to look.</summary>
/// <param name="Theme">Null for the theme of the game being played.</param>
/// <param name="Style">Null for the menus of the console the game is for.</param>
public sealed record LookChoice(AppTheme? Theme = null, Brightness Brightness = Brightness.Automatic, MenuStyle? Style = null)
{
    /// <summary>What to call each choice, with the automatic one first.</summary>
    public static IReadOnlyList<(AppTheme? Theme, string Label)> Themes { get; } =
        [(null, "Match the game I am playing"), .. AppTheme.All.Select(t => ((AppTheme?)t, t.Name))];

    public static IReadOnlyList<(Brightness Brightness, string Label)> Brightnesses { get; } =
        [(Brightness.Automatic, "Automatic"), (Brightness.Light, "Light"), (Brightness.Dark, "Dark")];

    public static IReadOnlyList<(MenuStyle? Style, string Label)> Styles { get; } =
        [(null, "Match the game's console"), (MenuStyle.GameBoy, "Game Boy"), (MenuStyle.Advance, "Game Boy Advance"), (MenuStyle.Ds, "DS")];

    /// <param name="game">The game being played, or the last one that was. Null if there is none.</param>
    public MenuColours For(Game? game, bool deviceIsDark)
    {
        AppTheme theme = Theme ?? ThemeOf(game);
        return new MenuColours(Style ?? MenuColours.StyleFor(game?.Console), theme, theme.IsDark(Brightness, deviceIsDark));
    }

    /// <summary>Hacks are known only by the game they were made from, so a name such as "Pokemon Unbound" goes first.</summary>
    public static AppTheme ThemeOf(Game? game)
    {
        if (game is null)
            return AppTheme.Standard;
        GameTitle? title = GameTitle.Read(game.RomPath);
        return title is { IsHack: false } ? AppTheme.ForGame(title.Name)
            : AppTheme.ForGame(game.Name) is var named && named != AppTheme.Standard ? named : AppTheme.ForGame(title?.Name);
    }

    /// <summary>Reads what <see cref="ToString"/> wrote. Anything it does not know becomes automatic.</summary>
    public static LookChoice Parse(string? text)
    {
        string[] parts = (text ?? "").Split(';');
        return new LookChoice(
            AppTheme.Find(parts[0]),
            Enum.TryParse(parts.ElementAtOrDefault(1), out Brightness brightness) && Enum.IsDefined(brightness) ? brightness : Brightness.Automatic,
            Enum.TryParse(parts.ElementAtOrDefault(2), out MenuStyle style) && Enum.IsDefined(style) ? style : null);
    }

    public override string ToString() => $"{Theme?.Name};{Brightness};{Style}";
}
