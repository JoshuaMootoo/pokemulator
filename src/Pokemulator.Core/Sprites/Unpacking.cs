using System.Buffers.Binary;

namespace Pokemulator.Core.Sprites;

/// <summary>Undoes the compression the games use for pictures.</summary>
internal static class Unpacking
{
    private const int MostBytes = 1 << 20;

    /// <summary>The compression built into the Game Boy Advance and DS, in both of its kinds.</summary>
    public static byte[] Lz(ReadOnlySpan<byte> packed)
    {
        const byte simple = 0x10, extended = 0x11;
        if (packed.Length < 4 || packed[0] is not (simple or extended))
            throw new InvalidDataException("A picture is not packed as expected.");
        int size = BinaryPrimitives.ReadInt32LittleEndian(packed) >>> 8, from = 4;
        if (size > MostBytes)
            throw new InvalidDataException("A picture is too big.");
        bool isExtended = packed[0] == extended;
        var result = new byte[size];
        for (int to = 0; to < size;)
        {
            int flags = Next(packed, ref from);
            for (int bit = 0x80; bit != 0 && to < size; bit >>= 1)
            {
                if ((flags & bit) == 0)
                {
                    result[to++] = (byte)Next(packed, ref from);
                    continue;
                }
                int first = Next(packed, ref from), count = (first >> 4) + (isExtended ? 1 : 3);
                if (isExtended && first >> 4 == 0)
                {
                    int second = Next(packed, ref from);
                    count = (first << 4 | second >> 4) + 0x11;
                    first = second;
                }
                else if (isExtended && first >> 4 == 1)
                {
                    int second = Next(packed, ref from), third = Next(packed, ref from);
                    count = ((first & 15) << 12 | second << 4 | third >> 4) + 0x111;
                    first = third;
                }
                int distance = ((first & 15) << 8 | Next(packed, ref from)) + 1;
                if (distance > to)
                    throw new InvalidDataException("A picture is damaged.");
                for (int i = 0; i < count && to < size; i++, to++)
                    result[to] = result[to - distance];
            }
        }
        return result;
    }

    /// <summary>Gold, Silver and Crystal's own compression.</summary>
    public static byte[] Gen2(ReadOnlySpan<byte> packed)
    {
        const int end = 0xFF, longCommand = 7;
        var result = new List<byte>(0x400);
        int from = 0;
        while (true)
        {
            int first = Next(packed, ref from);
            if (first == end)
                return [.. result];
            int command = first >> 5, count = (first & 31) + 1;
            if (command == longCommand)
            {
                command = first >> 2 & 7;
                count = ((first & 3) << 8 | Next(packed, ref from)) + 1;
            }
            if (result.Count + count > MostBytes)
                throw new InvalidDataException("A picture is too big.");
            switch (command)
            {
                case 0: // As it is.
                    for (int i = 0; i < count; i++)
                        result.Add((byte)Next(packed, ref from));
                    break;
                case 1: // One byte, over and over.
                    byte same = (byte)Next(packed, ref from);
                    for (int i = 0; i < count; i++)
                        result.Add(same);
                    break;
                case 2: // Two bytes in turn.
                    byte even = (byte)Next(packed, ref from), odd = (byte)Next(packed, ref from);
                    for (int i = 0; i < count; i++)
                        result.Add(i % 2 == 0 ? even : odd);
                    break;
                case 3:
                    for (int i = 0; i < count; i++)
                        result.Add(0);
                    break;
                default: // Earlier bytes again: as they were, mirrored, or backwards.
                    int place = Next(packed, ref from);
                    int start = place >= 0x80 ? result.Count - (place & 0x7F) - 1 : place << 8 | Next(packed, ref from);
                    for (int i = 0; i < count; i++)
                    {
                        int at = command == 6 ? start - i : start + i;
                        if ((uint)at >= result.Count)
                            throw new InvalidDataException("A picture is damaged.");
                        result.Add(command == 5 ? Mirror(result[at]) : result[at]);
                    }
                    break;
            }
        }
    }

    private static byte Mirror(byte value)
    {
        int result = 0;
        for (int i = 0; i < 8; i++)
            result |= (value >> i & 1) << 7 - i;
        return (byte)result;
    }

    private static int Next(ReadOnlySpan<byte> packed, ref int at) =>
        at < packed.Length ? packed[at++] : throw new InvalidDataException("A picture is cut short.");
}

/// <summary>
/// Undoes Red, Blue and Yellow's own compression, which works on pairs of bits, a column at a time. How it works was
/// worked out by pret, and this follows the version in the Universal Pokemon Randomizer.
/// </summary>
internal ref struct Gen1Unpacking
{
    private static ReadOnlySpan<byte> FromEven => [0x0, 0x1, 0x3, 0x2, 0x7, 0x6, 0x4, 0x5, 0xf, 0xe, 0xc, 0xd, 0x8, 0x9, 0xb, 0xa];
    private static ReadOnlySpan<byte> FromOdd => [0xf, 0xe, 0xc, 0xd, 0x8, 0x9, 0xb, 0xa, 0x0, 0x1, 0x3, 0x2, 0x7, 0x6, 0x4, 0x5];

    private readonly ReadOnlySpan<byte> _packed;
    private int _bit;

    private Gen1Unpacking(ReadOnlySpan<byte> packed) => _packed = packed;

    /// <summary>Gives the picture's squares down each column in turn, and its size in squares.</summary>
    public static (byte[] Data, int Width, int Height) Unpack(ReadOnlySpan<byte> packed) => new Gen1Unpacking(packed).Unpack();

    private (byte[], int, int) Unpack()
    {
        int width = ReadBits(4), height = ReadBits(4);
        if (width == 0 || height == 0)
            throw new InvalidDataException("A picture has no size.");
        var planes = new byte[2][];
        int first = ReadBits(1);
        planes[first] = ReadPlane(width, height);
        int mode = ReadBits(1);
        if (mode == 1)
            mode += ReadBits(1);
        planes[first ^ 1] = ReadPlane(width, height);

        // Each row of a plane was kept as what changed since the pixel before, and one plane perhaps as what differs from the other.
        Undo(planes[first], height * 8);
        if (mode != 1)
            Undo(planes[first ^ 1], height * 8);
        if (mode != 0)
        {
            for (int i = 0; i < planes[0].Length; i++)
                planes[first ^ 1][i] ^= planes[first][i];
        }

        var data = new byte[planes[0].Length * 2];
        for (int i = 0; i < planes[0].Length; i++)
            (data[i * 2], data[i * 2 + 1]) = (planes[0][i], planes[1][i]);
        return (data, width, height);
    }

    /// <summary>One bit for every pixel. The bytes go down the first eight pixels across, then the next eight.</summary>
    private byte[] ReadPlane(int width, int height)
    {
        int rows = height * 8, pairs = width * rows * 4;
        var plane = new byte[width * rows];
        bool isZeroes = ReadBits(1) == 0;
        for (int at = 0; at < pairs; isZeroes = !isZeroes)
        {
            if (isZeroes)
            {
                int length = 1;
                while (ReadBits(1) == 1)
                    length++;
                if (length > 16)
                    throw new InvalidDataException("A picture is damaged.");
                at += (1 << length) - 1 + ReadBits(length);
                continue;
            }
            while (at < pairs && ReadBits(2) is > 0 and var pair)
            {
                // Pairs go down a strip two pixels wide, then the strip to its right.
                int strip = at / rows, row = at % rows;
                plane[strip / 4 * rows + row] |= (byte)(pair << 6 - strip % 4 * 2);
                at++;
            }
        }
        return plane;
    }

    private static void Undo(byte[] plane, int rows)
    {
        for (int row = 0; row < rows; row++)
        {
            int last = 0;
            for (int i = row; i < plane.Length; i += rows)
            {
                int high = (last == 0 ? FromEven : FromOdd)[plane[i] >> 4];
                int low = ((high & 1) == 0 ? FromEven : FromOdd)[plane[i] & 15];
                last = low & 1;
                plane[i] = (byte)(high << 4 | low);
            }
        }
    }

    private int ReadBits(int count)
    {
        int value = 0;
        for (; count > 0; count--, _bit++)
        {
            if (_bit / 8 >= _packed.Length)
                throw new InvalidDataException("A picture is cut short.");
            value = value << 1 | _packed[_bit / 8] >> (7 - _bit % 8) & 1;
        }
        return value;
    }
}
