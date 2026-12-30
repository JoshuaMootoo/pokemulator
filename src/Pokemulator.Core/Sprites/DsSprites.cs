using System.Buffers.Binary;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Sprites;

/// <summary>Pictures from the fourth and fifth generations.</summary>
internal sealed class DsSprites : SpriteBook
{
    private const int IconSize = 32, PaletteSize = 32, PaletteStart = 40, PictureStart = 48;

    private readonly NdsRom _rom;
    private readonly Files _files;
    private readonly ArchiveFile _fronts, _icons;
    private readonly byte[] _iconPalettes;

    private DsSprites(NdsRom rom, Files files)
    {
        (_rom, _files) = (rom, files);
        _fronts = rom.OpenArchive(files.Fronts);
        _icons = rom.OpenArchive(files.Icons);
        _iconPalettes = _icons[0][PaletteStart..];
    }

    /// <summary>Where a game keeps its pictures.</summary>
    /// <param name="IsBackwards">Whether pictures are scrambled from the end, as in Diamond and Pearl.</param>
    /// <param name="FirstIcon">The file with the icon of species 0, which does not exist.</param>
    private sealed record Files(string Fronts, string Icons, bool IsBackwards = false, bool IsGen5 = false, int FirstIcon = 7);

    private static Files? FilesOf(string gameCode) => gameCode[..3] switch
    {
        "ADA" or "APA" => new("poketool/pokegra/pokegra.narc", "poketool/icongra/poke_icon.narc", IsBackwards: true),
        "CPU" => new("poketool/pokegra/pl_pokegra.narc", "poketool/icongra/pl_poke_icon.narc"),
        "IPK" or "IPG" => new("a/0/0/4", "a/0/2/0"),
        "IRB" or "IRA" or "IRE" or "IRD" => new("a/0/0/4", "a/0/0/7", IsGen5: true, FirstIcon: 8),
        _ => null,
    };

    public static DsSprites? TryOpen(NdsRom rom) => FilesOf(rom.GameCode) is { } files ? new DsSprites(rom, files) : null;

    private protected override Picture? ReadFront(SpriteKey key) => _files.IsGen5 ? ReadGen5Front(key) : ReadGen4Front(key);

    private Picture? ReadGen4Front(SpriteKey key)
    {
        const int perSpecies = 6, front = 2, palettes = 4, width = 160, height = 80;
        int first = key.Species * perSpecies;
        byte[] raw = _fronts[first + front + 1]; // The male, and then the female for those that are never male.
        if (raw.Length == 0)
            raw = _fronts[first + front];
        if (raw.Length < PictureStart + width * height / 2)
            return null;
        Span<byte> data = raw.AsSpan(PictureStart, width * height / 2);
        Unscramble(data, _files.IsBackwards);
        int[] palette = Tiles.Palette(_fronts[first + palettes + (key.IsShiny ? 1 : 0)].AsSpan(PaletteStart, PaletteSize));

        // Two pictures side by side, for a small movement. These are not in squares.
        var pixels = new int[height * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < height; x++)
                pixels[y * height + x] = palette[data[(y * width + x) / 2] >> (x % 2 * 4) & 15];
        }
        return new Picture(height, height, pixels);
    }

    private static void Unscramble(Span<byte> data, bool isBackwards)
    {
        int last = data.Length / 2 - 1;
        uint key = BinaryPrimitives.ReadUInt16LittleEndian(data[(isBackwards ? last * 2 : 0)..]);
        for (int i = 0; i <= last; i++)
        {
            Span<byte> pair = data[((isBackwards ? last - i : i) * 2)..];
            BinaryPrimitives.WriteUInt16LittleEndian(pair, (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(pair) ^ key));
            key = key * 0x41C64E6D + 0x6073;
        }
    }

    private Picture ReadGen5Front(SpriteKey key)
    {
        const int perSpecies = 20, palettes = 18, packedWidth = 64, packedHeight = 144, size = 96;
        int first = key.Species * perSpecies;
        int[] palette = Tiles.Palette(_fronts[first + palettes + (key.IsShiny ? 1 : 0)].AsSpan(PaletteStart, PaletteSize));
        byte[] data = Unpacking.Lz(_fronts[first]);
        Picture packed = Tiles.Draw16(data.AsSpan(PictureStart), packedWidth, packedHeight, palette);

        // It is cut up to fit a narrower sheet: a big square, two columns of strips, a wide piece, and two more columns.
        var pixels = new int[size * size];
        Copy(0, 0, 64, 64, 0, 0);
        for (int strip = 0; strip < 8; strip++)
            Copy(strip % 2 * 32, 64 + strip / 2 * 8, 32, 8, 64, strip * 8);
        Copy(0, 96, 64, 32, 0, 64);
        for (int strip = 0; strip < 4; strip++)
            Copy(strip % 2 * 32, 128 + strip / 2 * 8, 32, 8, 64, 64 + strip * 8);
        return new Picture(size, size, pixels);

        void Copy(int fromX, int fromY, int width, int height, int toX, int toY)
        {
            for (int y = 0; y < height; y++)
                packed.Pixels.AsSpan((fromY + y) * packedWidth + fromX, width).CopyTo(pixels.AsSpan((toY + y) * size + toX));
        }
    }

    private protected override Picture? ReadIcon(SpriteKey key)
    {
        byte[] raw = _icons[_files.FirstIcon + key.Species * (_files.IsGen5 ? 2 : 1)];
        if (raw.Length < PictureStart + IconSize * IconSize / 2)
            return null;
        ReadOnlySpan<byte> data = raw.AsSpan(PictureStart, IconSize * IconSize / 2);
        return Front(key with { IsShiny = false }) is { } front ? DrawInClosestPalette(data, front) : null;
    }

    /// <summary>
    /// The icons share a few palettes, and which one each uses is deep in the program. The right one is easy to tell
    /// though: it has the colours of the Pokemon.
    /// </summary>
    private Picture DrawInClosestPalette(ReadOnlySpan<byte> data, Picture front)
    {
        HashSet<int> wanted = [.. front.Pixels.Where(p => p != 0)];
        Picture? best = null;
        double least = double.MaxValue;
        for (int i = 0; (i + 1) * PaletteSize <= _iconPalettes.Length && i < 6; i++)
        {
            Picture icon = Tiles.Draw16(data, IconSize, IconSize, Tiles.Palette(_iconPalettes.AsSpan(i * PaletteSize, PaletteSize)));
            double difference = icon.Pixels.Where(p => p != 0).GroupBy(p => p).Sum(g => g.Count() * Math.Sqrt(wanted.Min(w => Distance(w, g.Key))));
            if (difference < least)
                (best, least) = (icon, difference);
        }
        return best ?? throw new InvalidDataException("The icons have no colours.");

        static int Distance(int a, int b)
        {
            int red = (a >> 16 & 255) - (b >> 16 & 255), green = (a >> 8 & 255) - (b >> 8 & 255), blue = (a & 255) - (b & 255);
            return red * red + green * green + blue * blue;
        }
    }

    public override void Dispose()
    {
        _rom.Dispose();
        base.Dispose();
    }
}
