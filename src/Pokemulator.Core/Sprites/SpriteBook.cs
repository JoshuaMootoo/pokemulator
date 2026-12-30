using Pokemulator.Core.Emulation;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Sprites;

/// <summary>
/// The pictures of the Pokemon in a game, read from the player's own copy when they are first wanted. The apps come with
/// none. A hack that keeps its pictures somewhere else just has none.
/// </summary>
public abstract class SpriteBook : IDisposable
{
    private readonly Lock _gate = new();
    private readonly Dictionary<(SpriteKey, bool), Picture?> _read = [];

    /// <summary>Returns null for a game whose pictures cannot be found.</summary>
    public static SpriteBook? Open(string romPath)
    {
        FileStream? file = null;
        try
        {
            file = File.OpenRead(romPath);
            Span<byte> start = stackalloc byte[RomHeader.Length];
            file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            SpriteBook? book = RomHeader.Identify(start) switch
            {
                GameConsole.Ds => DsSprites.TryOpen(new NdsRom(file)),
                GameConsole.GameBoyAdvance => Gen3Sprites.TryOpen(new RomFile(file, GameConsole.GameBoyAdvance)),
                GameConsole.GameBoy => GameBoySprites.TryOpen(new RomFile(file, GameConsole.GameBoy)),
                _ => null,
            };
            if (book is null)
                file.Dispose();
            return book;
        }
        catch (Exception error) when (IsExpected(error))
        {
            file?.Dispose();
            return null;
        }
    }

    /// <summary>How it looks in battle, with no empty space around it.</summary>
    public Picture? Front(SpriteKey key) => Find(key, isIcon: false);

    /// <summary>The small picture on the party screen. The Game Boy games only have a few of those to share, so there it is the same as in battle.</summary>
    public Picture? Icon(SpriteKey key) => Find(key, isIcon: true) ?? Front(key);

    public virtual void Dispose() => GC.SuppressFinalize(this);

    private Picture? Find(SpriteKey key, bool isIcon)
    {
        if (key.IsEgg)
            return Picture.Egg;
        lock (_gate)
        {
            if (_read.TryGetValue((key, isIcon), out Picture? known))
                return known;
            Picture? picture = null;
            try
            {
                picture = key.Species > 0 ? (isIcon ? ReadIcon(key) : ReadFront(key))?.Trim() : null;
            }
            catch (Exception error) when (IsExpected(error))
            {
            }
            return _read[(key, isIcon)] = picture;
        }
    }

    private protected abstract Picture? ReadFront(SpriteKey key);

    private protected virtual Picture? ReadIcon(SpriteKey key) => null;

    // Damaged pictures can point anywhere.
    private static bool IsExpected(Exception error) =>
        error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException or ObjectDisposedException or OverflowException;
}

/// <summary>Shows a game file at the addresses the console would.</summary>
internal sealed class RomFile(FileStream file, GameConsole console) : IGameMemory, IDisposable
{
    public const uint AdvanceStart = 0x08000000;
    private const int BankSize = 0x4000;

    public long Length => file.Length;

    public void Read(uint address, Span<byte> destination)
    {
        destination.Clear();
        long at = console == GameConsole.GameBoyAdvance ? (long)address - AdvanceStart
            : (address & 0xFFFF) < BankSize ? address & 0xFFFF : (address >> 16) * BankSize + (address & 0xFFFF) - BankSize;
        if (at < 0 || at >= file.Length)
            return; // Nothing answers there.
        file.Position = at;
        file.ReadAtLeast(destination, destination.Length, throwOnEndOfStream: false);
    }

    /// <summary>Up to so many bytes, or as many as are left.</summary>
    public byte[] ReadUpTo(uint address, int length)
    {
        var data = new byte[length];
        Read(address, data);
        return data;
    }

    public void Write(uint address, ReadOnlySpan<byte> data) => throw new NotSupportedException("A game file is only read.");

    public void Dispose() => file.Dispose();
}
