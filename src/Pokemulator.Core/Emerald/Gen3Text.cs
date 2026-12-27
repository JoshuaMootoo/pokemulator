using System.Text;

namespace Pokemulator.Core.Emerald;

/// <summary>The character encoding used by the western Gen 3 games.</summary>
public static class Gen3Text
{
    private const byte Terminator = 0xFF;

    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        var text = new StringBuilder(bytes.Length);
        foreach (byte value in bytes)
        {
            if (value == Terminator)
                break;
            text.Append(value switch
            {
                0x00 or 0xFE => ' ',
                0x1B => 'é',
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
                >= 0xBB and <= 0xD4 => (char)('A' + (value - 0xBB)),
                >= 0xD5 and <= 0xEE => (char)('a' + (value - 0xD5)),
                _ => '?',
            });
        }
        return text.ToString().Trim();
    }

    /// <summary>Turns the game's capitals into normal names: "MT. PYRE" becomes "Mt. Pyre".</summary>
    public static string ToTitleCase(string text)
    {
        var result = new StringBuilder(text.Length);
        bool startOfWord = true;
        foreach (char c in text)
        {
            result.Append(startOfWord ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
            startOfWord = c is ' ' or '-' or '.';
        }
        return result.ToString();
    }
}
