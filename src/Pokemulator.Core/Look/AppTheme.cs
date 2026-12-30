namespace Pokemulator.Core.Look;

/// <summary>How bright the app is.</summary>
public enum Brightness
{
    /// <summary>What the theme is best in, or else whatever the phone or PC is set to.</summary>
    Automatic,
    Light,
    Dark,
}

/// <summary>
/// A colour theme named after a game. Only a hue and a strength: <see cref="MenuColours"/> works every shade out from them.
/// The colours are the same as in the randomiser app.
/// </summary>
/// <param name="Prefers">What Automatic brightness means for this theme, or Automatic to follow the device.</param>
public sealed record AppTheme(string Name, float Hue, float Strength, Brightness Prefers = Brightness.Automatic)
{
    public static AppTheme Standard { get; } = new("Standard purple", 262, 0.55f);

    /// <summary>Every theme, in the order the games came out.</summary>
    public static IReadOnlyList<AppTheme> All { get; } =
    [
        Standard,
        new("Red", 2, 0.75f),
        new("Blue", 222, 0.75f),
        new("Yellow", 50, 0.85f),
        new("Gold", 42, 0.70f),
        new("Silver", 212, 0.14f),
        new("Crystal", 188, 0.65f),
        new("Ruby", 348, 0.75f),
        new("Sapphire", 228, 0.70f),
        new("Emerald", 152, 0.70f),
        new("FireRed", 14, 0.85f),
        new("LeafGreen", 105, 0.60f),
        new("Unbound", 288, 0.60f),
        new("Diamond", 206, 0.60f),
        new("Pearl", 330, 0.50f),
        new("Platinum", 268, 0.16f),
        new("HeartGold", 34, 0.85f),
        new("SoulSilver", 216, 0.28f),
        new("Black", 0, 0, Brightness.Dark),
        new("White", 0, 0, Brightness.Light),
        new("Black 2", 205, 0.45f, Brightness.Dark),
        new("White 2", 355, 0.45f, Brightness.Light),
    ];

    public static AppTheme? Find(string? name) => All.FirstOrDefault(t => t.Name == name);

    /// <summary>The theme for a game, by the longest name that fits: "Pokemon FireRed" is FireRed, not Red.</summary>
    /// <param name="title">Such as "Pokemon Black 2" or "FireRed ROM hacks".</param>
    public static AppTheme ForGame(string? title) => title is null ? Standard
        : All.Skip(1).Where(t => title.Contains(t.Name, StringComparison.OrdinalIgnoreCase)).MaxBy(t => t.Name.Length) ?? Standard;

    public bool IsDark(Brightness wanted, bool deviceIsDark) => wanted switch
    {
        Brightness.Light => false,
        Brightness.Dark => true,
        _ => Prefers == Brightness.Automatic ? deviceIsDark : Prefers == Brightness.Dark,
    };
}
