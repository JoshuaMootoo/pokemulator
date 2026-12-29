namespace Pokemulator.Core.Emulation;

/// <summary>How fast a game runs.</summary>
public enum GameSpeed
{
    Half,
    Normal,
    Double,
    Triple,
    Quadruple,
}

public static class GameSpeeds
{
    /// <summary>Every speed the player can pick, slowest first, with what to call it.</summary>
    public static IReadOnlyList<(GameSpeed Speed, string Label)> All { get; } =
    [
        (GameSpeed.Half, "0.5x"),
        (GameSpeed.Normal, "1x"),
        (GameSpeed.Double, "2x"),
        (GameSpeed.Triple, "3x"),
        (GameSpeed.Quadruple, "4x"),
    ];

    public static string Label(this GameSpeed speed) => All.First(s => s.Speed == speed).Label;

    /// <summary>How many frames to run for the sound of one.</summary>
    internal static int FramesPerSound(this GameSpeed speed) => speed switch
    {
        GameSpeed.Double => 2,
        GameSpeed.Triple => 3,
        GameSpeed.Quadruple => 4,
        _ => 1,
    };
}
