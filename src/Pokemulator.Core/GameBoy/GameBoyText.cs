using System.Text;

namespace Pokemulator.Core.GameBoy;

/// <summary>The character encoding of the English Game Boy and Game Boy Color games.</summary>
internal static class GameBoyText
{
    public const byte Terminator = 0x50;

    // Pairs of letters the games squeeze into one character. The two generations keep them in different places.
    private static readonly Dictionary<byte, string> Pairs = new()
    {
        [0xBB] = "'d", [0xBC] = "'l", [0xBD] = "'s", [0xBE] = "'t", [0xBF] = "'v", [0xE4] = "'r", [0xE5] = "'m",
        [0xD0] = "'d", [0xD1] = "'l", [0xD2] = "'m", [0xD3] = "'r", [0xD4] = "'s", [0xD5] = "'t", [0xD6] = "'v",
        [0x4A] = "PKMN", [0x54] = "Poké", [0x56] = "……", [0xE1] = "PK", [0xE2] = "MN",
    };

    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        var text = new StringBuilder(bytes.Length);
        foreach (byte value in bytes)
        {
            if (value == Terminator)
                break;
            if (Pairs.TryGetValue(value, out string? pair))
                text.Append(pair);
            else
                text.Append(DecodeCharacter(value));
        }
        return text.ToString().Trim();
    }

    /// <summary>Whether the games have every character in the text.</summary>
    public static bool CanEncode(string text) => text.All(c => EncodeCharacter(c) is not null);

    /// <summary>Encodes text without the terminator. Throws if the games lack a character.</summary>
    public static byte[] Encode(string text) =>
        [.. text.Select(c => EncodeCharacter(c) ?? throw new ArgumentException($"No encoding for '{c}'."))];

    private static char DecodeCharacter(byte value) => value switch
    {
        0x7F or 0x1F or 0x22 or 0x4E or 0x4F or 0x51 or 0x55 => ' ', // Spaces and line breaks.
        >= 0x80 and <= 0x99 => (char)('A' + (value - 0x80)),
        0x9A => '(',
        0x9B => ')',
        0x9C => ':',
        0x9D => ';',
        0x9E => '[',
        0x9F => ']',
        >= 0xA0 and <= 0xB9 => (char)('a' + (value - 0xA0)),
        0xBA or 0xEA => 'é',
        0x75 => '…',
        0xE0 => '\'',
        0xE3 => '-',
        0xE6 => '?',
        0xE7 => '!',
        0xE8 or 0xF2 => '.',
        0xE9 => '&',
        0xEF => '♂',
        0xF1 => '×',
        0xF3 => '/',
        0xF4 => ',',
        0xF5 => '♀',
        >= 0xF6 => (char)('0' + (value - 0xF6)),
        _ => '?',
    };

    private static byte? EncodeCharacter(char c) => c switch
    {
        ' ' => 0x7F,
        >= 'A' and <= 'Z' => (byte)(0x80 + c - 'A'),
        >= 'a' and <= 'z' => (byte)(0xA0 + c - 'a'),
        >= '0' and <= '9' => (byte)(0xF6 + c - '0'),
        '(' => 0x9A,
        ')' => 0x9B,
        ':' => 0x9C,
        ';' => 0x9D,
        '[' => 0x9E,
        ']' => 0x9F,
        '\'' or '’' => 0xE0,
        '-' => 0xE3,
        '?' => 0xE6,
        '!' => 0xE7,
        '.' => 0xE8,
        '♂' => 0xEF,
        '×' => 0xF1,
        '/' => 0xF3,
        ',' => 0xF4,
        '♀' => 0xF5,
        _ => null,
    };
}
