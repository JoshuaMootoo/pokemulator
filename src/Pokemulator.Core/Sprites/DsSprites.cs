using System.Buffers.Binary;
using Pokemulator.Core.Gen4;
using Pokemulator.Core.Gen5;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Sprites;

/// <summary>Pictures from the fourth and fifth generations.</summary>
internal sealed class DsSprites : SpriteBook
{
    private const int IconSize = 32, IconPalettes = 3, PaletteSize = 32, PaletteStart = 40, PictureStart = 48, Unown = 201;

    private readonly NdsRom _rom;
    private readonly Files _files;
    private readonly ArchiveFile _fronts, _icons;
    private readonly ArchiveFile? _letters;
    private readonly byte[] _iconPalettes, _iconPaletteOf;

    private DsSprites(NdsRom rom, Files files)
    {
        (_rom, _files) = (rom, files);
        _fronts = rom.OpenArchive(files.Fronts);
        _icons = rom.OpenArchive(files.Icons);
        _letters = files.Letters is { } letters ? rom.OpenArchive(letters.Archive) : null;
        _iconPalettes = _icons[0][PaletteStart..];
        _iconPaletteOf = ReadIconPaletteOf(rom);
    }

    /// <summary>Where a game keeps its pictures.</summary>
    /// <param name="IsBackwards">Whether pictures are scrambled from the end, as in Diamond and Pearl.</param>
    /// <param name="FirstIcon">The file with the icon of species 0, which does not exist.</param>
    /// <param name="SecondUnown">Unown's B, counted like a species, with the rest after it. In Gen 4 only the icons have those.</param>
    private sealed record Files(string Fronts, string Icons, int SecondUnown, LetterFiles? Letters = null, bool IsBackwards = false, bool IsGen5 = false,
        int FirstIcon = 7);

    /// <summary>Where a Gen 4 game keeps Unown in battle, from A: among the Pokemon with more than one form.</summary>
    /// <param name="Palettes">The file with the usual colours, just before the shiny ones.</param>
    private sealed record LetterFiles(string Archive, int Palettes);

    private static Files? FilesOf(string gameCode) => gameCode[..3] switch
    {
        "ADA" or "APA" => new("poketool/pokegra/pokegra.narc", "poketool/icongra/poke_icon.narc", SecondUnown: 500,
            new("poketool/pokegra/otherpoke.narc", Palettes: 136), IsBackwards: true),
        "CPU" => new("poketool/pokegra/pl_pokegra.narc", "poketool/icongra/pl_poke_icon.narc", SecondUnown: 500,
            new("poketool/pokegra/pl_otherpoke.narc", Palettes: 156)),
        "IPK" or "IPG" => new("a/0/0/4", "a/0/2/0", SecondUnown: 500, new("a/1/1/4", Palettes: 160)),
        "IRB" or "IRA" => new("a/0/0/4", "a/0/0/7", SecondUnown: 652, IsGen5: true),
        "IRE" or "IRD" => new("a/0/0/4", "a/0/0/7", SecondUnown: 685, IsGen5: true, FirstIcon: 8),
        _ => null,
    };

    public static DsSprites? TryOpen(NdsRom rom) => FilesOf(rom.GameCode) is { } files ? new DsSprites(rom, files) : null;

    private protected override Picture? ReadFront(SpriteKey key) => _files.IsGen5 ? ReadGen5Front(key) : ReadGen4Front(key);

    /// <summary>Reads which colours each icon uses, or nothing for a game whose program is not known.</summary>
    private static byte[] ReadIconPaletteOf(NdsRom rom)
    {
        const int moreThanEnough = 0x400;
        if ((Gen4Layout.For(rom.GameCode)?.IconPalettes ?? Gen5Layout.For(rom.GameCode)?.IconPalettes) is not { } address)
            return [];
        byte[] program = rom.ReadProgram();
        int start = (int)(address - rom.ProgramAddress);
        return start >= 0 && start + moreThanEnough <= program.Length ? program[start..(start + moreThanEnough)] : [];
    }

    private int IndexOf(SpriteKey key) => key is { Species: Unown, Form: > 0 } ? _files.SecondUnown + key.Form - 1 : key.Species;

    private Picture? ReadGen4Front(SpriteKey key)
    {
        const int perSpecies = 6, front = 2, palettes = 4, width = 160, height = 80;
        const int firstLetter = 8, perLetter = 2; // From behind, and then from the front.
        int first = key.Species * perSpecies;
        byte[] raw, colours;
        if (key.Species == Unown && _letters is not null)
        {
            raw = _letters[firstLetter + key.Form * perLetter + 1];
            colours = _letters[_files.Letters!.Palettes + (key.IsShiny ? 1 : 0)];
        }
        else
        {
            raw = _fronts[first + front + 1]; // The male, and then the female for those that are never male.
            if (raw.Length == 0)
                raw = _fronts[first + front];
            colours = _fronts[first + palettes + (key.IsShiny ? 1 : 0)];
        }
        if (raw.Length < PictureStart + width * height / 2)
            return null;
        Span<byte> data = raw.AsSpan(PictureStart, width * height / 2);
        Unscramble(data, _files.IsBackwards);
        int[] palette = Tiles.Palette(colours.AsSpan(PaletteStart, PaletteSize));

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
        int first = IndexOf(key) * perSpecies;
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
        const int palettePart = 0xF; // In Gen 5 the other half is for the female's.
        byte[] raw = _icons[_files.FirstIcon + IndexOf(key) * (_files.IsGen5 ? 2 : 1)];
        if (raw.Length < PictureStart + IconSize * IconSize / 2)
            return null;
        ReadOnlySpan<byte> data = raw.AsSpan(PictureStart, IconSize * IconSize / 2);
        // The letters all look like the first, and Black 2 and White 2 list them in another order than the icons.
        if (key.Species < _iconPaletteOf.Length && (_iconPaletteOf[key.Species] & palettePart) is < IconPalettes and var known)
            return DrawIcon(data, known);
        return Front(key with { IsShiny = false }) is { } front ? DrawInClosestPalette(data, front) : null;
    }

    private Picture DrawIcon(ReadOnlySpan<byte> data, int palette) =>
        Tiles.Draw16(data, IconSize, IconSize, Tiles.Palette(_iconPalettes.AsSpan(palette * PaletteSize, PaletteSize)));

    /// <summary>
    /// For a game whose list of which icon uses which palette is not known: the one most like the colours of the Pokemon.
    /// It is only a guess, and wrong for about one in five.
    /// </summary>
    private Picture DrawInClosestPalette(ReadOnlySpan<byte> data, Picture front)
    {
        HashSet<int> wanted = [.. front.Pixels.Where(p => p != 0)];
        Picture? best = null;
        double least = double.MaxValue;
        for (int i = 0; (i + 1) * PaletteSize <= _iconPalettes.Length && i < IconPalettes; i++)
        {
            Picture icon = DrawIcon(data, i);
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
