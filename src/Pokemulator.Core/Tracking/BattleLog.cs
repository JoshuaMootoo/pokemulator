using System.Text.RegularExpressions;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Tracking;

/// <summary>
/// The latest messages of a battle, used to tell what a Pokemon died of. All the games say much the same things
/// in much the same words, whatever else about their battles is different.
/// </summary>
/// <param name="stale">What was on screen before the battle, which has nothing to do with it.</param>
internal sealed partial class BattleLog(string? stale)
{
    private const int MostMessages = 40;

    // Dying to these is the user's own doing. After any other move, look further back for what did it.
    private static readonly HashSet<string> Sacrifices = new(StringComparer.OrdinalIgnoreCase)
    {
        "Selfdestruct", "Self-Destruct", "Explosion", "Misty Explosion", "Memento", "Healing Wish", "Lunar Dance", "Final Gambit",
        "Curse", "Mind Blown", "Steel Beam", "Chloroblast",
    };

    private readonly List<string> _messages = [];
    private string? _stale = stale;

    /// <summary>Takes in what is on screen now.</summary>
    public void Add(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text == _stale)
            return;
        _stale = null;
        text = Plain(Spaces().Replace(text, " ").Trim());
        if (_messages.Count > 0 && _messages[^1] is var last && (text == last || last.StartsWith(text, StringComparison.Ordinal)))
            return;
        // Some games write a letter at a time.
        if (_messages.Count > 0 && text.StartsWith(_messages[^1], StringComparison.Ordinal))
            _messages.RemoveAt(_messages.Count - 1);
        _messages.Add(text);
        if (_messages.Count > MostMessages)
            _messages.RemoveAt(0);
    }

    /// <summary>Whether the game has said that one of the player's Pokemon fainted.</summary>
    public bool HasFainted(string nickname) => FaintOf(nickname) >= 0;

    /// <summary>What killed one of the player's Pokemon, to go after "died at Route 1", or null if the battle never said.</summary>
    public string? CauseOfDeath(string nickname)
    {
        int faint = FaintOf(nickname);
        for (int i = (faint < 0 ? _messages.Count : faint) - 1; i >= 0; i--)
        {
            if (CauseIn(i, nickname) is { } cause)
                return cause;
        }
        return null;
    }

    private int FaintOf(string nickname) => _messages.FindLastIndex(m => Regex.IsMatch(m, $"^{Regex.Escape(Plain(nickname))} fainted", RegexOptions.IgnoreCase));

    private string? CauseIn(int index, string nickname)
    {
        string text = _messages[index], own = Regex.Escape(Plain(nickname));

        if (Used().Match(text) is { Success: true } used)
        {
            string user = used.Groups["user"].Value, move = Name(used.Groups["move"].Value);
            if (Opponent().IsMatch(user))
                return $"to {Name(user)}'s {move}";
            if (user.Equals(Plain(nickname), StringComparison.OrdinalIgnoreCase))
                return Sacrifices.Contains(move) ? $"after using {move}" : null;
            // An item, or in a double battle a move that also hits the user's partner.
            return null;
        }

        // These say "it", so whose turn it is matters.
        if (text.Contains("hurt itself in", StringComparison.OrdinalIgnoreCase) || text.Contains("crashed", StringComparison.OrdinalIgnoreCase))
        {
            bool isConfusion = text.Contains("hurt itself", StringComparison.OrdinalIgnoreCase);
            string? turn = _messages.Take(index + 1).LastOrDefault(m => !ItHurtItself().IsMatch(m) && (Matches(m, $"^{own}\\b") || Opponent().IsMatch(m)));
            return turn is null || Opponent().IsMatch(turn) ? null : isConfusion ? "by hurting itself in confusion" : "by crashing after a missed kick";
        }

        if (Unleashed().Match(text) is { Success: true } bide)
            return $"to {Name(bide.Groups["user"].Value)}'s Bide";
        if (Find(text, $"^(?<who>.+?) took (?:down with it, )?{own}(?: down)? with it|^(?<who>.+?) took down with it, {own}") is { } bond)
            return $"to {Name(bond.Groups["who"].Value)}'s Destiny Bond";
        if (Matches(text, $"^{own}'s perish count (?:fell to|is) 0"))
            return "to Perish Song";
        if (Matches(text, $"leech seed saps {own}|^{own}'s health is sapped by leech seed"))
            return "to Leech Seed";
        if (Matches(text, $"^the sandstorm hits {own}|^{own} (?:is|was) buffeted by the (?:vicious )?sandstorm"))
            return "in a sandstorm";
        if (Matches(text, $"^{own} (?:is|was) (?:pelted|buffeted|stricken) by (?:the )?hail"))
            return "in the hail";
        if (Matches(text, $"^pointed stones dug into {own}"))
            return "to Stealth Rock";
        if (Matches(text, $"^{own}(?:'s| is| was)? (?:hit with|damaged by(?: the)?) recoil"))
            return "from recoil";
        if (Matches(text, $"^{own} (?:is locked in|has) a nightmare"))
            return "to a nightmare";
        if (Matches(text, $"^{own} (?:is|was) afflicted by the curse"))
            return "to a curse";
        if (Matches(text, $"^{own} (?:is|was) tormented"))
            return "to Bad Dreams";
        if (Matches(text, $"^{own} lost some of its hp"))
            return "from its Life Orb";
        if (Matches(text, $"^{own} sucked up the liquid ooze|^it sucked up the liquid ooze"))
            return "to Liquid Ooze";
        if (Find(text, $"^{own} took the (?<what>.+?) attack") is { } late)
            return $"to {Name(late.Groups["what"].Value)}";
        if (Find(text, $"^(?<what>.+?'s .+?) hurts? {own}\\b") is { } ability)
            return $"to {Name(ability.Groups["what"].Value)}";
        if (Find(text, $"^{own}(?:'s| is| was)? hurt by (?:the |its )?(?<what>[^!.]+)") is { } hurt)
        {
            string what = Name(hurt.Groups["what"].Value);
            return what.ToLowerInvariant() switch
            {
                "poison" => "from poison",
                "burn" => "from its burn",
                "curse" => "to a curse",
                _ => $"to {what}",
            };
        }
        return null;
    }

    /// <summary>Not every game has the same apostrophe.</summary>
    private static string Plain(string text) => text.Replace('’', '\'');

    private static Match? Find(string text, string pattern) =>
        Regex.Match(text, pattern, RegexOptions.IgnoreCase) is { Success: true } match ? match : null;

    private static bool Matches(string text, string pattern) => Find(text, pattern) is not null;

    /// <summary>"Foe PIDGEY" becomes "Pidgey", and "GUST" becomes "Gust".</summary>
    private static string Name(string text)
    {
        string name = Opponent().Replace(text, "").Trim();
        int owner = name.LastIndexOf("'s ", StringComparison.Ordinal);
        return owner < 0 ? GameText.ToTitleCase(name)
            : $"{GameText.ToTitleCase(name[..owner])}'s {GameText.ToTitleCase(name[(owner + 3)..])}";
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^(?:enemy|foe|wild|the foe's|the wild|the opposing|opposing) ", RegexOptions.IgnoreCase)]
    private static partial Regex Opponent();

    [GeneratedRegex(@"^(?<user>.+?) used (?<move>[^!.]+)", RegexOptions.IgnoreCase)]
    private static partial Regex Used();

    [GeneratedRegex(@"^(?<user>(?:enemy|foe|wild|the foe's|the wild|the opposing) .+?) unleashed energy", RegexOptions.IgnoreCase)]
    private static partial Regex Unleashed();

    [GeneratedRegex(@"^it hurt itself", RegexOptions.IgnoreCase)]
    private static partial Regex ItHurtItself();
}
