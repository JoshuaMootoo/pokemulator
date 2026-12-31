using System.Globalization;
using System.Text.Json;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Tracking;

/// <summary>The rules the game can be stopped from breaking, that the tracker can also just point out.</summary>
[Flags]
public enum WatchedRules
{
    None = 0,
    DeadStayDead = 1,
    Encounters = 2,
    LevelCap = 4,
}

/// <summary>What happens when every Pokemon in the party has fainted.</summary>
public enum WhiteoutRule
{
    /// <summary>The run is over. It is backed up and the game starts again.</summary>
    EndsRun,

    /// <summary>It is counted, and the game carries on.</summary>
    Counted,

    Ignored,
}

/// <summary>The rules for one run. Those the game can be made to enforce are, and breaking the others is recorded.</summary>
public sealed record NuzlockeRules
{
    // Not init-only: the JSON reader would then turn rules missing from older records off instead of using these defaults.
    // No lists either, as two sets of rules have to be equal when everything in them is.

    public const int MostEncounters = 6, MostCapOffset = 20;

    public static NuzlockeRules Classic { get; } = new();
    public static NuzlockeRules Hardcore { get; } = new() { LevelCap = true, NoBattleItems = true, SetMode = true };

    /// <summary>Those of the rules below that are only pointed out when broken, and not enforced.</summary>
    public WatchedRules OnlyWarn { get; set; }

    public WhiteoutRule Whiteouts { get; set; }

    /// <summary>A Pokemon that died stays at 0 HP, whatever heals it.</summary>
    public bool DeadStayDead { get; set; } = true;

    /// <summary>Poke Balls cannot be used once an area's encounters are gone.</summary>
    public bool OneCatchPerArea { get; set; } = true;

    /// <summary>How many wild Pokemon count in each area.</summary>
    public int EncountersPerArea { get; set; } = 1;

    /// <summary>Wild Pokemon from a line you already own do not use up an area's encounter.</summary>
    public bool DupesClause { get; set; } = true;

    /// <summary>Only the very same species is a duplicate, and not what it evolves from or into.</summary>
    public bool DupesAreExact { get; set; }

    /// <summary>Shiny Pokemon can always be caught.</summary>
    public bool ShinyClause { get; set; } = true;

    /// <summary>Everything caught needs a nickname. Recorded when broken.</summary>
    public bool Nicknames { get; set; }

    /// <summary>No gifts, trades or eggs after the starter. Recorded when broken.</summary>
    public bool NoGifts { get; set; }

    /// <summary>No two living Pokemon in the party share a first type. Recorded when broken.</summary>
    public bool UniqueTypes { get; set; }

    /// <summary>Pokemon stop gaining experience at the next boss's top level.</summary>
    public bool LevelCap { get; set; }

    /// <summary>How far above the boss's top level the cap is, or below it if negative.</summary>
    public int CapOffset { get; set; }

    /// <summary>The player's own cap for each boss in turn, like "15,,32". Where there is none, the usual one applies.</summary>
    public string? OwnCaps { get; set; }

    /// <summary>Only Poke Balls can be used from the bag in battle.</summary>
    public bool NoBattleItems { get; set; }

    /// <summary>Which items <see cref="NoBattleItems"/> is about.</summary>
    public ItemKinds RefusedItems { get; set; }

    /// <summary>Limits <see cref="NoBattleItems"/> to trainer battles.</summary>
    public bool ItemsInWildBattles { get; set; }

    /// <summary>Keeps the game's battle style on Set.</summary>
    public bool SetMode { get; set; }

    /// <summary>Loading a save state also takes this record back to when the state was made.</summary>
    public bool RewindWithStates { get; set; } = true;

    /// <summary>Anything else the player wants to hold themselves to, in their own words.</summary>
    public string? Notes { get; set; }

    /// <summary>Whether a rule that is on is also enforced.</summary>
    public bool Enforces(WatchedRules rule) => (OnlyWarn & rule) == 0;

    /// <summary>The level cap for a boss.</summary>
    /// <param name="boss">Its position among the bosses.</param>
    public int CapFor(int boss, int topLevel) => Math.Clamp(OwnCapFor(boss) ?? topLevel + CapOffset, 1, 100);

    public int? OwnCapFor(int boss) =>
        OwnCaps?.Split(',') is { } caps && boss < caps.Length && int.TryParse(caps[boss], NumberStyles.None, CultureInfo.InvariantCulture, out int cap) ? cap : null;

    /// <summary>The form <see cref="OwnCaps"/> takes.</summary>
    public static string? JoinCaps(IEnumerable<int?> caps) =>
        string.Join(',', caps.Select(c => c?.ToString(CultureInfo.InvariantCulture))).TrimEnd(',') is { Length: > 0 } text ? text : null;

    /// <summary>As text, for the app's settings.</summary>
    public string ToText() => JsonSerializer.Serialize(this, RunJson.Default.NuzlockeRules);

    /// <summary>Returns the usual rules if the text is missing or damaged.</summary>
    public static NuzlockeRules Parse(string? text)
    {
        try
        {
            return text is null ? new NuzlockeRules() : JsonSerializer.Deserialize(text, RunJson.Default.NuzlockeRules) ?? new NuzlockeRules();
        }
        catch (JsonException)
        {
            return new NuzlockeRules();
        }
    }
}

/// <summary>Rules the player has saved under a name, to use again.</summary>
public sealed record RulePreset(string Name, NuzlockeRules Rules)
{
    /// <summary>Those that come with the app.</summary>
    public static IReadOnlyList<RulePreset> BuiltIn { get; } = [new("Classic", NuzlockeRules.Classic), new("Hardcore", NuzlockeRules.Hardcore)];

    /// <summary>As text, for the app's settings.</summary>
    public static string ToText(IEnumerable<RulePreset> presets) => JsonSerializer.Serialize([.. presets], RunJson.Default.RulePresetArray);

    /// <summary>Returns none if the text is missing or damaged.</summary>
    public static IReadOnlyList<RulePreset> Parse(string? text)
    {
        try
        {
            return text is null ? [] : [.. (JsonSerializer.Deserialize(text, RunJson.Default.RulePresetArray) ?? []).Where(p => p is { Name: not null, Rules: not null })];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Adds a preset, in place of any other with its name.</summary>
    /// <remarks>Levels set for each boss are left out, because they only suit one game.</remarks>
    public static IReadOnlyList<RulePreset> Add(IEnumerable<RulePreset> presets, string name, NuzlockeRules rules) =>
        [.. presets.Where(p => !p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Append(new RulePreset(name, rules with { OwnCaps = null }))
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
}
