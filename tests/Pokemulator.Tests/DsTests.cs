using System.Runtime.InteropServices;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Tests;

/// <summary>Runs a homemade DS program on the real melonDS core. Its source is in tests/fake-rom/ds.</summary>
public sealed class DsTests : IDisposable
{
    private const uint Status = 0x02300000;
    private const uint PenDown = 0x40;
    private readonly string _directory = Directory.CreateTempSubdirectory("pokemulator").FullName;
    private readonly string _rom = Path.Combine(AppContext.BaseDirectory, "test.nds");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string SavePath => Path.Combine(_directory, "a.sav");

    [Fact]
    public void Knows_a_ds_game_from_its_header()
    {
        byte[] rom = File.ReadAllBytes(_rom);
        Assert.Equal(GameConsole.Ds, RomHeader.Identify(rom));
        rom[0x20]++;
        Assert.Null(RomHeader.Identify(rom));
        Assert.Null(RomHeader.Identify(rom.AsSpan(0, 100)));
    }

    [SkippableFact]
    public void Draws_plays_sound_and_reads_the_buttons_and_pen()
    {
        RequireCore();
        using var emulator = new Emulator(_rom, SavePath);
        Assert.Equal((256, 384, true), (emulator.Width, emulator.Height, emulator.HasShoulderButtons));
        var samples = new short[8192];
        Run(emulator, 60);
        emulator.ReadAudio(samples);
        int total = 0;
        for (int i = 0; i < 60; i++)
        {
            emulator.RunFrame(GameKeys.A);
            total += emulator.ReadAudio(samples) / 2;
        }

        Assert.InRange(total / (60 / 59.826), 32000, 33500);
        Assert.Contains(samples, s => s > 500);
        Assert.Equal((uint)GameKeys.A, emulator.ReadU32(Status + 4));
        var pixels = new uint[emulator.Width * emulator.Height];
        Marshal.Copy(emulator.VideoBuffer, (int[])(object)pixels, 0, pixels.Length);
        Assert.All([(32, 0x0000F8u), (96, 0x00F800u), (160, 0xF80000u), (224, 0xF8F8F8u)],
            bar => Assert.Equal(bar.Item2, pixels[bar.Item1] & 0xF8F8F8)); // Red, green, blue, and white for A.

        emulator.Touch(new ScreenPoint(100, 50));
        Run(emulator, 3);
        Assert.Equal(PenDown, emulator.ReadU32(Status + 0x10));
        emulator.Touch(null);
        Run(emulator, 3, GameKeys.X);
        Assert.Equal(1u, emulator.ReadU32(Status + 0x10));
        Run(emulator, 3, GameKeys.Y);
        Assert.Equal(2u, emulator.ReadU32(Status + 0x10));
    }

    [SkippableFact]
    public void Saves_and_save_states_persist_and_a_bad_state_changes_nothing()
    {
        RequireCore();
        string state = Path.Combine(_directory, "a.state"), bad = Path.Combine(_directory, "bad.state");
        using (var emulator = new Emulator(_rom, SavePath))
        {
            Run(emulator, 60);
            Assert.True(emulator.SaveState(state));
            uint before = emulator.ReadU32(Status);
            Run(emulator, 60, GameKeys.A);
            uint after = emulator.ReadU32(Status);
            Assert.True(after > before);

            File.WriteAllBytes(bad, File.ReadAllBytes(state)[..1000]);
            Assert.False(emulator.LoadState(bad));
            Assert.Equal(after, emulator.ReadU32(Status));
            Assert.Equal(0x42, File.ReadAllBytes(SavePath)[0]); // Written while the game runs, not only at the end.

            Assert.True(emulator.LoadState(state));
            Assert.Equal(before, emulator.ReadU32(Status));
            Run(emulator, 60, GameKeys.A);
        }
        byte[] save = File.ReadAllBytes(SavePath);
        Assert.Equal((512 * 1024, 0x42), (save.Length, save[0]));
        using (var emulator = new Emulator(_rom, SavePath))
            Run(emulator, 1);
        Assert.Equal(save, File.ReadAllBytes(SavePath));
    }

    [SkippableFact]
    public void Plays_in_a_session_and_resumes()
    {
        RequireCore();
        using (var session = new GameSession(_rom, _directory, new GameSessionTests.NoAudio()) { Keys = GameKeys.A })
        {
            Assert.Null(session.Tracker);
            Assert.Equal(GameConsole.Ds, session.Console);
            GameSessionTests.RunFrames(session, 90);
            session.SaveState(1);
            session.Pause();
            Assert.Equal(0x42, File.ReadAllBytes(Path.Combine(_directory, GameSession.SaveFileName))[0]);
            Assert.True(session.LoadState(1));
        }
        Assert.True(File.Exists(Path.Combine(_directory, GameSession.SuspendFileName)));
        using var again = new GameSession(_rom, _directory, new GameSessionTests.NoAudio());
        Assert.False(File.Exists(Path.Combine(_directory, GameSession.SuspendFileName)));
    }

    private static void Run(Emulator emulator, int frames, GameKeys keys = GameKeys.None)
    {
        for (int i = 0; i < frames; i++)
            emulator.RunFrame(keys);
    }

    private static void RequireCore() => Skip.IfNot(
        NativeLibrary.TryLoad("nuzds", typeof(Emulator).Assembly, null, out _),
        "libnuzds has not been built for this computer. See the README.");
}
