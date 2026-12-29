using System.Text.Json;
using System.Text.Json.Serialization;
using Pokemulator.Core.Input;
using Pokemulator.Core.Reports;

namespace Pokemulator.Desktop;

/// <summary>Choices that apply to every game, kept as text in one file. Backups carry them in the same form.</summary>
internal sealed class Settings
{
    // The first three are shared with the phone app, whose settings are otherwise its own.
    private const string EncountersKey = "encounters", SpecialKey = "special", HideGiftsKey = "hideGifts";
    private const string ControlsKey = "pcControls", MutedKey = "pcMuted", TrackerKey = "pcTracker", WindowKey = "pcWindow";

    private static readonly string[] Known = [EncountersKey, SpecialKey, HideGiftsKey, ControlsKey, MutedKey, TrackerKey];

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
