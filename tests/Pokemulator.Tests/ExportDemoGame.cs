using Pokemulator.Core.Games;
using Pokemulator.Core.Gen3;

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

        FakeRom fireRed = DemoGame.Create(randomised: false, GameLayouts.All.First(l => l.Title.EndsWith("FireRed")));
        fireRed.SetAreaName(88, "PALLET TOWN");
        fireRed.SetAreaName(104, "ROUTE 4");
        fireRed.SetAreaName(105, "ROUTE 5");
        fireRed.Save(folder, "Fake FireRed.gba");
    }
}
