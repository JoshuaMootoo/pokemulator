using System.Text;

namespace Pokemulator.Core.Games;

public static class GameText
{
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
