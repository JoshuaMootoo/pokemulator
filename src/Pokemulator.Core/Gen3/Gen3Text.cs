using System.Text;

namespace Pokemulator.Core.Gen3;

/// <summary>The character encoding used by the western Gen 3 games.</summary>
public static class Gen3Text
{
    internal const byte Terminator = 0xFF;
    private const byte Placeholder = 0xFD; // The next byte picks a word to insert, such as the rival's name.
    private const byte Control = 0xFC; // The next byte is an instruction, which Ruby and Sapphire have inside town names.

    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        var text = new StringBuilder(bytes.Length);
        for (int i = 0; i < bytes.Length && bytes[i] != Terminator; i++)
        {
            byte value = bytes[i];
            if (value is Placeholder or Control)
            {
                i++;
                continue;
            }
            text.Append(value switch
            {
                0x00 or 0xFE => ' ',
                0x1B => 'é',
                0x2D => '&',
                >= 0xA1 and <= 0xAA => (char)('0' + (value - 0xA1)),
                0xAB => '!',
                0xAC => '?',
                0xAD => '.',
                0xAE => '-',
                0xB0 => '…',
                0xB1 => '“',
                0xB2 => '”',
                0xB3 => '‘',
                0xB4 => '’',
                0xB5 => '♂',
                0xB6 => '♀',
                0xB8 => ',',
                0xBA => '/',
                0xF0 => ':',
                >= 0xBB and <= 0xD4 => (char)('A' + (value - 0xBB)),
                >= 0xD5 and <= 0xEE => (char)('a' + (value - 0xD5)),
                _ => '?',
            });
        }
        return text.ToString().Trim();
    }

    /// <summary>Whether the game has every character in the text.</summary>
    public static bool CanEncode(string text) => text.All(c => EncodeCharacter(c) is not null);

    /// <summary>Encodes text without the terminator. Throws if the game lacks a character.</summary>
    internal static byte[] Encode(string text) =>
        [.. text.Select(c => EncodeCharacter(c) ?? throw new ArgumentException($"No encoding for '{c}'."))];

    private static byte? EncodeCharacter(char c) => c switch
    {
        ' ' => 0x00,
        'é' => 0x1B,
        '&' => 0x2D,
        >= '0' and <= '9' => (byte)(0xA1 + c - '0'),
        '!' => 0xAB,
        '?' => 0xAC,
        '.' => 0xAD,
        '-' => 0xAE,
        '…' => 0xB0,
        '“' or '"' => 0xB1,
        '”' => 0xB2,
        '‘' => 0xB3,
        '’' or '\'' => 0xB4,
        '♂' => 0xB5,
        '♀' => 0xB6,
        ',' => 0xB8,
        '/' => 0xBA,
        >= 'A' and <= 'Z' => (byte)(0xBB + c - 'A'),
        >= 'a' and <= 'z' => (byte)(0xD5 + c - 'a'),
        _ => null,
    };

    /// <summary>Turns the game's capitals into normal names: "MT. PYRE" becomes "Mt. Pyre". Leaves names that are already in lower case.</summary>
    public static string ToTitleCase(string text)
    {
        if (text.Any(char.IsAsciiLetterLower))
            return text;
        var result = new StringBuilder(text.Length);
        bool startOfWord = true;
        foreach (char c in text)
        {
            result.Append(startOfWord ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
            startOfWord = c is ' ' or '-' or '.' or '&';
        }
        return result.Replace(" Of ", " of ").ToString();
    }
}
