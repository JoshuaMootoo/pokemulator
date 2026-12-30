using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Look;

/// <summary>Small pictures drawn for these apps, as rows of letters. A dot is empty.</summary>
public static class PixelArt
{
    /// <summary>The mark beside a chosen row.</summary>
    public static IReadOnlyList<string> Cursor { get; } = ["k...", "kk..", "kkk.", "kkkk", "kkk.", "kk..", "k..."];

    public static IReadOnlyList<string> Cog { get; } =
        ["...kkk...", ".k.kkk.k.", ".kkkkkkk.", "kkk...kkk", "kkk...kkk", "kkk...kkk", ".kkkkkkk.", ".k.kkk.k.", "...kkk..."];

    /// <summary>A paint palette, for choosing the theme.</summary>
    public static IReadOnlyList<string> Palette { get; } =
        ["...kkkkk...", ".kkkkkkkkk.", "kkk..k..kkk", "kkk..k..kkk", "kkkkkkkkkkk", "k..kkkkkkkk", "k..kkkk....", "kkkkkk.....", ".kkkkkk....", "...kkkk...."];

    /// <summary>Two arrows, for swapping the DS's screens.</summary>
    public static IReadOnlyList<string> Swap { get; } =
        ["..k........", ".kkk....k..", "kkkkk...k..", "..k.....k..", "..k.....k..", "..k.....k..", "..k...kkkkk", "..k....kkk.", "........k.."];

    private static readonly string[] GameBoyCartridge = ["kkkkkkkkkkk", "kwwwwwwwwwk", "kwkkkkkkkwk", "kwkccccckwk", "kwkccccckwk", "kwkccccckwk",
        "kwkkkkkkkwk", "kwwwwwwwwwk", "kwwwkkkwwwk", "kwwwwkwwwwk", ".kkkkkkkkk."];
    private static readonly string[] AdvanceCartridge = [".kkkkkkkkkkk.", "kwwwwwwwwwwwk", "kwkkkkkkkkkwk", "kwkccccccckwk", "kwkccccccckwk", "kwkkkkkkkkkwk",
        "kwwwwwwwwwwwk", ".kkkkkkkkkkk."];
    private static readonly string[] DsCard = ["kkkkkkkkk.", "kwwwwwwwkk", "kwkkkkkwwk", "kwkccckwwk", "kwkccckwwk", "kwkccckwwk", "kwkkkkkwwk", "kwwwwwwwwk", "kkkkkkkkkk"];

    /// <summary>A cartridge whose label, the letter c, takes the game's colour.</summary>
    public static IReadOnlyList<string> Cartridge(GameConsole? console) => console switch
    {
        GameConsole.GameBoy => GameBoyCartridge,
        GameConsole.GameBoyAdvance => AdvanceCartridge,
        _ => DsCard,
    };

    /// <summary>The colour of a letter on a cartridge.</summary>
    public static uint CartridgeColour(char letter, AppTheme theme) => letter switch
    {
        'k' => 0xFF222222,
        'w' => Shades.White,
        _ => Shades.Hsl(theme.Hue, theme.Strength, theme.Name.StartsWith("Black", StringComparison.Ordinal) ? 0.25f : 0.55f),
    };
}
