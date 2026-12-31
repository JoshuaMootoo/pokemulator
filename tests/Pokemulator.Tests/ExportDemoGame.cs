using System.Globalization;
using System.Runtime.InteropServices;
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
        FakeRom emerald = DemoGame.Create(randomised: true);
        AddSprites(emerald, folder);
        emerald.Save(folder, "Fake Emerald (randomised).gba");

        DemoGame.CreateWhiteout().Save(folder, "Fake Emerald (whiteout).gba");

        FakeRom fireRed = DemoGame.Create(randomised: false, GameLayouts.All.First(l => l.Title.EndsWith("FireRed")));
        fireRed.SetAreaName(88, "PALLET TOWN");
        fireRed.SetAreaName(104, "ROUTE 4");
        fireRed.SetAreaName(105, "ROUTE 5");
        fireRed.Save(folder, "Fake FireRed.gba");
    }

    /// <summary>
    /// Adds pictures from files called "sprite 283.bin" and so on in the folder, to see how they look in the app. Each has
    /// 16 colours as the console keeps them, then 64 by 64 numbers for the battle picture and 32 by 32 for the icon.
    /// </summary>
    private static void AddSprites(FakeRom rom, string folder)
    {
        foreach (string file in Directory.GetFiles(folder, "sprite *.bin"))
        {
            byte[] data = File.ReadAllBytes(file);
            ushort[] palette = MemoryMarshal.Cast<byte, ushort>(data.AsSpan(0, 32)).ToArray();
            rom.SetSprite(int.Parse(Path.GetFileNameWithoutExtension(file)[7..], CultureInfo.InvariantCulture),
                data[32..(32 + 64 * 64)], data[(32 + 64 * 64)..], palette, palette);
        }
    }
}
