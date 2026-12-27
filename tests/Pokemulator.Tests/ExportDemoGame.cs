namespace Pokemulator.Tests;

public class ExportDemoGame
{
    /// <summary>Set POKEMULATOR_DEMO_ROM to a folder to get the fake game as files you can open in the app.</summary>
    [SkippableFact]
    public void Writes_the_fake_game_when_asked()
    {
        string? folder = Environment.GetEnvironmentVariable("POKEMULATOR_DEMO_ROM");
        Skip.If(string.IsNullOrEmpty(folder), "POKEMULATOR_DEMO_ROM is not set.");
        DemoGame.Create(randomised: true).Save(folder, "Fake Emerald (randomised).gba");
    }
}
