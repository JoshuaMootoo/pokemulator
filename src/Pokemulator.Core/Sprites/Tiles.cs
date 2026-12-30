using System.Buffers.Binary;

namespace Pokemulator.Core.Sprites;

/// <summary>The ways the consoles store pictures: as squares of 8 by 8 pixels, whose numbers pick from a palette.</summary>
internal static class Tiles
{
    private const int Size = 8;

    /// <summary>From the 15 bits all the consoles use.</summary>
    public static int Colour(ushort raw)
    {
        return unchecked((int)0xFF000000) | Channel(0) << 16 | Channel(5) << 8 | Channel(10);

        int Channel(int shift)
        {
            int five = raw >> shift & 31;
            return five << 3 | five >> 2;
        }
    }

    /// <param name="firstIsClear">Whether the first colour stands for nothing being there.</param>
    public static int[] Palette(ReadOnlySpan<byte> raw, bool firstIsClear = true)
    {
        var colours = new int[raw.Length / 2];
        for (int i = firstIsClear ? 1 : 0; i < colours.Length; i++)
            colours[i] = Colour(BinaryPrimitives.ReadUInt16LittleEndian(raw[(i * 2)..]));
        return colours;
    }

    /// <summary>A picture with 16 colours, from the Game Boy Advance or DS.</summary>
    /// <param name="width">In pixels, like <paramref name="height"/>.</param>
    public static Picture Draw16(ReadOnlySpan<byte> data, int width, int height, ReadOnlySpan<int> palette)
    {
        if (data.Length < width * height / 2 || palette.Length < 16)
            throw new InvalidDataException("A picture is cut short.");
        var pixels = new int[width * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            int tile = i / (Size * Size), inTile = i % (Size * Size), across = width / Size;
            int x = tile % across * Size + inTile % Size, y = tile / across * Size + inTile / Size;
            pixels[y * width + x] = palette[data[i / 2] >> (i % 2 * 4) & 15];
        }
        return new Picture(width, height, pixels);
    }

    /// <summary>A Pokemon with 4 colours, from the Game Boy. Its squares go down each column in turn.</summary>
    /// <param name="width">In squares, like <paramref name="height"/>.</param>
    public static Picture Draw4(ReadOnlySpan<byte> data, int width, int height, ReadOnlySpan<int> palette)
    {
        const int tileSize = 16;
        if (data.Length < width * height * tileSize)
            throw new InvalidDataException("A picture is cut short.");
        var pixels = new int[width * height * Size * Size];
        for (int tile = 0; tile < width * height; tile++)
        {
            for (int y = 0; y < Size; y++)
            {
                int low = data[tile * tileSize + y * 2], high = data[tile * tileSize + y * 2 + 1];
                int start = (tile % height * Size + y) * width * Size + tile / height * Size;
                for (int x = 0; x < Size; x++)
                    pixels[start + x] = palette[low >> (7 - x) & 1 | (high >> (7 - x) & 1) << 1];
            }
        }
        return new Picture(width * Size, height * Size, pixels);
    }
}
