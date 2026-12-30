using System.Buffers.Binary;
using Pokemulator.Core.Sprites;

namespace Pokemulator.Tests;

public class SpriteTests
{
    [Fact]
    public void Unpacks_the_built_in_compression()
    {
        // "ABC", then 9 bytes from 3 back.
        Assert.Equal("ABCABCABCABC"u8, Unpacking.Lz([0x10, 12, 0, 0, 0b0001_0000, .. "ABC"u8, 0x60, 0x02]));
        // The other kind counts from 1, and has two longer forms.
        Assert.Equal("ABCABCABCABC"u8, Unpacking.Lz([0x11, 12, 0, 0, 0b0001_0000, .. "ABC"u8, 0x80, 0x02]));
        Assert.Equal(Enumerable.Repeat((byte)7, 1 + 0x11 + 0x111), Unpacking.Lz([0x11, 0x23, 0x01, 0, 0b0110_0000, 7, 0x00, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00]));
        Assert.Throws<InvalidDataException>(() => Unpacking.Lz([0x10, 12, 0, 0, 0x80, 0x60, 0x02]));
        Assert.Throws<InvalidDataException>(() => Unpacking.Lz([0x10, 12, 0, 0]));
    }

    [Fact]
    public void Unpacks_the_Gold_and_Silver_compression()
    {
        byte[] packed =
        [
            0x02, 1, 2, 0b1000_0001, // As it is.
            0x21, 9, // The same twice.
            0x42, 5, 6, // Two in turn, three bytes.
            0x61, // Two zeroes.
            0x82, 0x00, 0x00, // From the start, three bytes.
            0xA0, 0x00, 0x02, // The third byte, mirrored: which looks the same.
            0xA0, 0x00, 0x01, // The second byte, mirrored.
            0xC2, 0x00, 0x02, // Backwards from the third.
            0x81, 0x81, // From two back.
            0xE4, 0x00, 4, // The long form of "the same", once.
            0xFF,
        ];
        Assert.Equal([1, 2, 0x81, 9, 9, 5, 6, 5, 0, 0, 1, 2, 0x81, 0x81, 0x40, 0x81, 2, 1, 2, 1, 4], Unpacking.Gen2(packed));
        Assert.Throws<InvalidDataException>(() => Unpacking.Gen2([0x82, 0x01, 0x00]));
    }

    [Fact]
    public void Unpacks_the_Red_and_Blue_compression()
    {
        // One square with only its first two pixels set, in the first plane.
        string bits = "0001" + "0001" + "0" // One by one, starting with the low plane.
            + "1" + "10" + "00" // The first pixel is a change: a pair, then the end of the pairs.
            + Zeroes(7) + "10" + "00" + Zeroes(23) // The third pixel is a change back.
            + "0"  // Both planes are kept as changes.
            + "0" + "11110" + "00001"; // Nothing but zeroes, 32 pairs.
        (byte[] data, int width, int height) = Gen1Unpacking.Unpack(Pack(bits));
        Assert.Equal((1, 1), (width, height));
        Assert.Equal([0xC0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], data);
        Assert.Throws<InvalidDataException>(() => Gen1Unpacking.Unpack([0x11, 0x00]));

        // So many ones, a zero, and what is left over in as many bits.
        static string Zeroes(int count)
        {
            int length = 1;
            while ((2 << length) - 1 <= count)
                length++;
            return new string('1', length - 1) + "0" + Convert.ToString(count - ((1 << length) - 1), 2).PadLeft(length, '0');
        }

        static byte[] Pack(string bits) => [.. bits.Chunk(8).Select(b => Convert.ToByte(new string(b).PadRight(8, '0'), 2)), 0, 0];
    }

    [Fact]
    public void Only_the_background_becomes_clear()
    {
        const int w = -1, k = unchecked((int)0xFF000000);
        var picture = new Picture(5, 4, [w, w, w, w, w, w, k, k, k, w, w, k, w, k, w, w, k, k, k, w]);
        Picture clear = picture.WithoutBackground(w).Trim()!;
        Assert.Equal((3, 3), (clear.Width, clear.Height));
        Assert.Equal([k, k, k, k, w, k, k, k, k], clear.Pixels);
        Assert.Null(new Picture(2, 1, [0, 0]).Trim());
    }

    [Fact]
    public void Reads_pictures_from_a_game()
    {
        var front = new byte[64 * 64];
        front[10 * 64 + 20] = 1; // Two dots, three across and one down from each other.
        front[11 * 64 + 23] = 2;
        var icon = new byte[32 * 32];
        icon[31 * 32 + 31] = 2;
        ushort[] normal = [0x7FFF, 0x001F, 0x03E0, .. new ushort[13]], shiny = [0x7FFF, 0x7C00, 0x03E0, .. new ushort[13]];
        var rom = new FakeRom();
        rom.SetSprite(FakeRom.Mudkip, front, icon, normal, shiny);
        string directory = Directory.CreateTempSubdirectory("sprites").FullName;
        try
        {
            using SpriteBook book = SpriteBook.Open(rom.Save(directory))!;
            Picture picture = book.Front(new SpriteKey(FakeRom.Mudkip))!;
            const int red = unchecked((int)0xFFFF0000), green = unchecked((int)0xFF00FF00), blue = unchecked((int)0xFF0000FF);
            Assert.Equal((4, 2), (picture.Width, picture.Height));
            Assert.Equal([red, 0, 0, 0, 0, 0, 0, green], picture.Pixels);
            Assert.Equal(blue, book.Front(new SpriteKey(FakeRom.Mudkip, IsShiny: true))!.Pixels[0]);
            Assert.Equal([green], book.Icon(new SpriteKey(FakeRom.Mudkip))!.Pixels);
            Assert.Same(Picture.Egg, book.Icon(new SpriteKey(FakeRom.Mudkip, IsEgg: true)));
            Assert.Null(book.Front(new SpriteKey(FakeRom.Pikachu)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
        Assert.Null(SpriteBook.Open("no such file"));
    }

    /// <summary>
    /// Checks a real copy and, with POKEMULATOR_SPRITE_SHEET set to a file name, draws all its Pokemon there to look at.
    /// The picture is the game's own, so it stays on the computer it was made on.
    /// </summary>
    [SkippableFact]
    public void Reads_a_real_copy()
    {
        string? path = Environment.GetEnvironmentVariable("POKEMULATOR_SPRITE_GAME");
        Skip.If(path is null, "No game to check.");
        using SpriteBook? book = SpriteBook.Open(path!);
        Assert.NotNull(book);
        var fronts = new List<Picture?>();
        var icons = new List<Picture?>();
        for (int species = 1; species <= 1300; species++)
        {
            fronts.Add(book.Front(new SpriteKey(species)));
            icons.Add(book.Icon(new SpriteKey(species)));
        }
        for (int form = 0; form < 28; form++)
        {
            fronts.Add(book.Front(new SpriteKey(201, form)));
            icons.Add(book.Icon(new SpriteKey(201, form)));
        }
        foreach (int species in new[] { 6, 25, 130, 150 })
        {
            fronts.Add(book.Front(new SpriteKey(species, IsShiny: true)));
            icons.Add(book.Icon(new SpriteKey(species, IsShiny: true)));
        }
        if (Environment.GetEnvironmentVariable("POKEMULATOR_SPRITE_SHEET") is { } sheet)
        {
            WriteSheet(sheet + " front.bmp", fronts, 96);
            WriteSheet(sheet + " icon.bmp", icons, 64);
        }
        Assert.True(fronts.Count(p => p is not null) > 150, $"Only {fronts.Count(p => p is not null)} pictures");
    }

    private static void WriteSheet(string path, List<Picture?> pictures, int cell)
    {
        const int across = 30, header = 54;
        int last = pictures.FindLastIndex(p => p is not null) + 1, width = across * cell, height = (last + across - 1) / across * cell;
        var file = new byte[header + width * height * 4];
        file.AsSpan(header).Fill(0xC0);
        "BM"u8.CopyTo(file);
        foreach ((int at, int value) in new[] { (2, file.Length), (10, header), (14, 40), (18, width), (22, -height), (26, 1 | 32 << 16) })
            BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(at), value);
        for (int i = 0; i < last; i++)
        {
            if (pictures[i] is not { } picture)
                continue;
            for (int p = 0; p < picture.Pixels.Length; p++)
            {
                int x = i % across * cell + p % picture.Width, y = i / across * cell + p / picture.Width;
                if (picture.Pixels[p] != 0 && p % picture.Width < cell && p / picture.Width < cell)
                    BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(header + (y * width + x) * 4), picture.Pixels[p]);
            }
        }
        File.WriteAllBytes(path, file);
    }
}
