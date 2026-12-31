using System.Text.Json;
using System.Text.Json.Serialization;
using Pokemulator.Core.Input;
using Pokemulator.Core.Library;
using Pokemulator.Core.Look;
using Pokemulator.Core.Reports;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Desktop;

/// <summary>Choices that apply to every game, kept as text in one file. Backups carry them in the same form.</summary>
internal sealed class Settings
{
    // These are shared with the phone app, whose settings are otherwise its own.
    private const string EncountersKey = "encounters", SpecialKey = "special", HideGiftsKey = "hideGifts", OrderKey = "gameOrder", RulesKey = "defaultRules", PresetsKey = "rulePresets", LookKey = "look", OneLargeKey = "oneLargeScreen";
    private const string ControlsKey = "pcControls", MutedKey = "pcMuted", TrackerKey = "pcTracker", WindowKey = "pcWindow", SeenVersionKey = "pcSeenVersion";

    private static readonly string[] Known = [EncountersKey, SpecialKey, HideGiftsKey, OrderKey, RulesKey, PresetsKey, LookKey, OneLargeKey, ControlsKey, MutedKey, TrackerKey];

    private readonly string _path;
    private readonly Dictionary<string, string> _values;

    public Settings(string path)
    {
        _path = path;
        try
        {
            _values = File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllBytes(path), SettingsJson.Default.DictionaryStringString) ?? [] : [];
        }
        catch (JsonException)
        {
            _values = [];
        }
    }

    public EncounterList Encounters
    {
        get => Enum.TryParse(_values.GetValueOrDefault(EncountersKey), out EncounterList list) && Enum.IsDefined(list) ? list : EncounterList.All;
        set => Set(EncountersKey, value.ToString());
    }

    /// <summary>Whether the encounter list includes gifts, trades and one-off battles.</summary>
    public bool ShowSpecial { get => GetBool(SpecialKey, true); set => Set(SpecialKey, value.ToString()); }

    /// <summary>Whether the encounter list keeps what a gift, egg or trade gives secret until the player has it.</summary>
    public bool HideGifts { get => GetBool(HideGiftsKey, false); set => Set(HideGiftsKey, value.ToString()); }

    /// <summary>The theme, brightness and style of the menus.</summary>
    public LookChoice Look { get => LookChoice.Parse(_values.GetValueOrDefault(LookKey)); set => Set(LookKey, value.ToString()); }

    /// <summary>Whether a DS game has one large screen, with the other small beside it.</summary>
    public bool OneLargeScreen { get => GetBool(OneLargeKey, true); set => Set(OneLargeKey, value.ToString()); }

    /// <summary>How the first screen lists the games.</summary>
    public GameOrder Order
    {
        get => Enum.TryParse(_values.GetValueOrDefault(OrderKey), out GameOrder order) && Enum.IsDefined(order) ? order : GameOrder.Name;
        set => Set(OrderKey, value.ToString());
    }

    /// <summary>What a new run's rules are, unless others are picked for it.</summary>
    public NuzlockeRules DefaultRules { get => NuzlockeRules.Parse(_values.GetValueOrDefault(RulesKey)); set => Set(RulesKey, value.ToText()); }

    /// <summary>Rules the player has saved to use again.</summary>
    public IReadOnlyList<RulePreset> Presets { get => RulePreset.Parse(_values.GetValueOrDefault(PresetsKey)); set => Set(PresetsKey, RulePreset.ToText(value)); }

    /// <summary>The version whose changes the player has been shown. Null before there was such a list.</summary>
    public string? SeenVersion { get => _values.GetValueOrDefault(SeenVersionKey); set => Set(SeenVersionKey, value ?? ""); }

    public bool Muted { get => GetBool(MutedKey, false); set => Set(MutedKey, value.ToString()); }

    /// <summary>Whether the tracker is open beside the game.</summary>
    public bool ShowTracker { get => GetBool(TrackerKey, true); set => Set(TrackerKey, value.ToString()); }

    public ControllerBindings Controls
    {
        get => _values.TryGetValue(ControlsKey, out string? text) ? ControllerBindings.Parse(text) : Desktop.Controls.Defaults;
        set => Set(ControlsKey, value.ToString());
    }

    /// <summary>The window's size, and whether it filled the screen. Not in backups, as it only suits this PC.</summary>
    public (double Width, double Height, bool Maximised)? Window
    {
        get => _values.GetValueOrDefault(WindowKey)?.Split(',') is [var width, var height, var maximised]
            && int.TryParse(width, out int w) && int.TryParse(height, out int h) && bool.TryParse(maximised, out bool m) ? (w, h, m) : null;
        set => Set(WindowKey, value is { } v ? $"{(int)v.Width},{(int)v.Height},{v.Maximised}" : "");
    }

    /// <summary>Every choice the player has made, as text for a backup.</summary>
    public Dictionary<string, string> Export()
    {
        Dictionary<string, string> settings = _values.Where(v => Known.Contains(v.Key)).ToDictionary();
        settings[EncountersKey] = Encounters.ToString();
        settings[SpecialKey] = ShowSpecial.ToString();
        settings[HideGiftsKey] = HideGifts.ToString();
        return settings;
    }

    /// <summary>Takes on the settings from a backup, skipping any that are not for a PC.</summary>
    public void Import(IReadOnlyDictionary<string, string> settings)
    {
        foreach (string key in Known)
        {
            if (settings.TryGetValue(key, out string? value))
                _values[key] = value;
        }
        Save();
    }

    private bool GetBool(string key, bool otherwise) => bool.TryParse(_values.GetValueOrDefault(key), out bool value) ? value : otherwise;

    private void Set(string key, string value)
    {
        if (_values.GetValueOrDefault(key) == value)
            return;
        _values[key] = value;
        Save();
    }

    private void Save()
    {
        File.WriteAllBytes(_path + ".tmp", JsonSerializer.SerializeToUtf8Bytes(_values, SettingsJson.Default.DictionaryStringString));
        File.Move(_path + ".tmp", _path, overwrite: true);
    }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class SettingsJson : JsonSerializerContext;
