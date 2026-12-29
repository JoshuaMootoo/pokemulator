using System.Buffers.Binary;
using System.Text;

namespace Pokemulator.Core.Gen5;

/// <summary>The files the Gen 5 games keep their text in. The characters themselves are ordinary Unicode.</summary>
internal static class Gen5Text
{
    private const ushort Terminator = 0xFFFF, Command = 0xF000, Compressed = 0xF100, LineBreak = 0xFFFE;
    private const char Male = '♂', Female = '♀';
    private const ushort GameMale = 0x246D, GameFemale = 0x246E, Ellipsis = 0x246C;

    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        Span<ushort> codes = stackalloc ushort[bytes.Length / 2];
        for (int i = 0; i < codes.Length; i++)
            codes[i] = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(i * 2)..]);
        return Decode(codes);
    }

    /// <summary>Whether the game's font is sure to have every character in a name.</summary>
    public static bool CanEncode(string name) => name.All(c => char.IsAsciiLetterOrDigit(c) || c is >= 'À' and <= 'ÿ' and not ('×' or '÷') || " .,!?-'’&/+:;()*#=~♂♀".Contains(c));

    /// <summary>Without a terminator.</summary>
    public static byte[] Encode(string name) => Encoding.Unicode.GetBytes(name.Replace('\'', '’').Replace(Male, (char)GameMale).Replace(Female, (char)GameFemale));

    /// <summary>Every line of one of the game's text files, in its order.</summary>
    public static string[] ReadLines(ReadOnlySpan<byte> file)
    {
        const int headerSize = 12, entrySize = 8;
        if (file.Length < headerSize + 4)
            return [];
        int count = BinaryPrimitives.ReadUInt16LittleEndian(file[2..]);
        int section = BinaryPrimitives.ReadInt32LittleEndian(file[headerSize..]);
        ReadOnlySpan<byte> lines = file[section..];
        var result = new string[count];
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> entry = lines[(4 + i * entrySize)..];
            int offset = BinaryPrimitives.ReadInt32LittleEndian(entry), length = BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]);
            if (offset < 0 || offset + (long)length * 2 > lines.Length)
                throw new InvalidDataException("One of the game's text files is damaged.");
            var codes = new ushort[length];
            for (int j = 0; j < length; j++)
                codes[j] = BinaryPrimitives.ReadUInt16LittleEndian(lines[(offset + j * 2)..]);
            Decrypt(codes);
            result[i] = Decode(codes);
        }
        return result;
    }

    /// <summary>Every line ends with the same character, which gives away the key it was scrambled with.</summary>
    private static void Decrypt(Span<ushort> codes)
    {
        if (codes.IsEmpty)
            return;
        ushort key = (ushort)(codes[^1] ^ Terminator);
        for (int i = codes.Length - 1; i >= 0; i--)
        {
            codes[i] ^= key;
            key = (ushort)(key >> 3 | key << 13);
        }
    }

    private static string Decode(ReadOnlySpan<ushort> codes)
    {
        if (codes.Length > 0 && codes[0] == Compressed)
            return Decode(Unpack(codes[1..]));
        var text = new StringBuilder(codes.Length);
        for (int i = 0; i < codes.Length && codes[i] != Terminator; i++)
        {
            if (codes[i] == Command)
            {
                // A command, how many numbers follow it, and those numbers.
                i += i + 2 < codes.Length ? 2 + codes[i + 2] : 2;
                continue;
            }
            text.Append(codes[i] switch
            {
                LineBreak => ' ',
                Ellipsis => '…',
                GameMale => Male,
                GameFemale => Female,
                _ => (char)codes[i],
            });
        }
        return text.ToString().Trim();
    }

    /// <summary>Some lines are squeezed into nine bits a character, filling every bit.</summary>
    private static ushort[] Unpack(ReadOnlySpan<ushort> packed)
    {
        const int bitsPerCharacter = 9, bitsPerNumber = 16, end = 0x1FF;
        var codes = new List<ushort>();
        int held = 0, bits = 0;
        foreach (ushort number in packed)
        {
            held |= number << bits;
            for (bits += bitsPerNumber; bits >= bitsPerCharacter; bits -= bitsPerCharacter)
            {
                int code = held & end;
                if (code == end)
                    return [.. codes];
                codes.Add((ushort)code);
                held >>= bitsPerCharacter;
            }
        }
        return [.. codes];
    }
}
