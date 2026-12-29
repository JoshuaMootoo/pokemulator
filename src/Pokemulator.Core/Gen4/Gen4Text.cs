using System.Buffers.Binary;
using System.Text;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen4;

/// <summary>The character encoding of the Gen 4 games, and the files they keep their text in.</summary>
internal static class Gen4Text
{
    public const ushort Terminator = 0xFFFF;
    private const ushort Space = 0x1DE, Compressed = 0xF100, Command = 0xFFFE;
    private const ushort Digits = 0x121, Capitals = 0x12B, SmallLetters = 0x145, Accented = 0x15F, Symbols = 0x19F;

    // Everything from "Œ" on. A space stands for a character with no equal.
    private const string SymbolList = "ŒœŞşªº¹²³$¡¿!?,.…·/‘’“”„«»()♂♀+-*#=&~:;♠♣♥♦★";

    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        Span<ushort> codes = bytes.Length <= 512 ? stackalloc ushort[bytes.Length / 2] : new ushort[bytes.Length / 2];
        for (int i = 0; i < codes.Length; i++)
            codes[i] = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(i * 2)..]);
        return Decode(codes);
    }

    public static string Decode(ReadOnlySpan<ushort> codes)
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
            text.Append(DecodeCharacter(codes[i]));
        }
        return text.ToString().Trim();
    }

    /// <summary>Whether the games have every character in the text.</summary>
    public static bool CanEncode(string text) => text.All(c => EncodeCharacter(c) is not null);

    /// <summary>Encodes text without the terminator. Throws if the games lack a character.</summary>
    public static byte[] Encode(string text)
    {
        var bytes = new byte[text.Length * 2];
        for (int i = 0; i < text.Length; i++)
        {
            ushort code = EncodeCharacter(text[i]) ?? throw new ArgumentException($"No encoding for '{text[i]}'.");
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), code);
        }
        return bytes;
    }

    /// <summary>Reads every line of one of the game's text files.</summary>
    public static string[] ReadLines(ReadOnlySpan<byte> file)
    {
        if (file.Length < 4)
            return [];
        int count = BinaryPrimitives.ReadUInt16LittleEndian(file);
        uint seed = BinaryPrimitives.ReadUInt16LittleEndian(file[2..]);
        var lines = new string[count];
        for (int i = 0; i < count; i++)
        {
            uint mask = seed * 765 * (uint)(i + 1) & 0xFFFF;
            mask |= mask << 16;
            ReadOnlySpan<byte> entry = file[(4 + i * 8)..];
            int offset = (int)(BinaryPrimitives.ReadUInt32LittleEndian(entry) ^ mask);
            int length = (int)(BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]) ^ mask);
            if (offset < 0 || length < 0 || offset + (long)length * 2 > file.Length)
                throw new InvalidDataException("One of the game's text files is damaged.");
            var codes = new ushort[length];
            uint key = 596947 * (uint)(i + 1);
            for (int j = 0; j < length; j++, key += 18749)
                codes[j] = (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(file[(offset + j * 2)..]) ^ key);
            lines[i] = Decode(codes);
        }
        return lines;
    }

    /// <summary>Some names are squeezed into nine bits a character, fifteen bits to a number.</summary>
    private static ushort[] Unpack(ReadOnlySpan<ushort> packed)
    {
        const int bitsPerCharacter = 9, bitsPerNumber = 15, end = 0x1FF;
        var codes = new List<ushort>();
        int held = 0, bits = 0;
        foreach (ushort number in packed)
        {
            held |= (number & 0x7FFF) << bits;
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

    private static char DecodeCharacter(ushort code) => code switch
    {
        Space or 0x0001 or >= 0xE000 => ' ', // Spaces and line breaks.
        >= Digits and < Capitals => (char)('0' + code - Digits),
        >= Capitals and < SmallLetters => (char)('A' + code - Capitals),
        >= SmallLetters and < Accented => (char)('a' + code - SmallLetters),
        >= Accented and < Symbols => (char)('À' + code - Accented),
        >= Symbols when code - Symbols < SymbolList.Length => SymbolList[code - Symbols],
        _ => '?',
    };

    private static ushort? EncodeCharacter(char c)
    {
        if (c == '\'')
            c = '’';
        return c switch
        {
            ' ' => Space,
            >= '0' and <= '9' => (ushort)(Digits + c - '0'),
            >= 'A' and <= 'Z' => (ushort)(Capitals + c - 'A'),
            >= 'a' and <= 'z' => (ushort)(SmallLetters + c - 'a'),
            >= 'À' and <= 'ÿ' => (ushort)(Accented + c - 'À'),
            _ => SymbolList.IndexOf(c) is >= 0 and var i ? (ushort)(Symbols + i) : null,
        };
    }
}
