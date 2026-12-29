using Android.Content;
using Pokemulator.Core.Input;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

/// <summary>Choices that apply to every game.</summary>
internal sealed class Preferences(Context context)
{
    private readonly ISharedPreferences _store = context.GetSharedPreferences("settings", FileCreationMode.Private)!;

    public EncounterList Encounters
    {
        get => (EncounterList)_store.GetInt("encounters", (int)EncounterList.All);
        set => _store.Edit()!.PutInt("encounters", (int)value)!.Apply();
    }

    /// <summary>Whether the encounter list includes gifts, trades and one-off battles.</summary>
    public bool ShowSpecial
    {
        get => _store.GetBoolean("special", true);
        set => _store.Edit()!.PutBoolean("special", value)!.Apply();
    }

    /// <summary>Whether the encounter list keeps what a gift, egg or trade gives secret until the player has it.</summary>
    public bool HideGifts
    {
        get => _store.GetBoolean("hideGifts", false);
        set => _store.Edit()!.PutBoolean("hideGifts", value)!.Apply();
    }

    public ControllerBindings Controller
    {
        get => _store.GetString("controller", null) is { } text ? ControllerBindings.Parse(text) : ControllerButtons.Defaults;
        set => _store.Edit()!.PutString("controller", value.ToString())!.Apply();
    }

    /// <summary>Whether the on-screen buttons go away while a controller is in use.</summary>
    public bool HideButtonsForController
    {
        get => _store.GetBoolean("hideButtons", true);
        set => _store.Edit()!.PutBoolean("hideButtons", value)!.Apply();
    }

    /// <summary>
    /// The on-screen buttons, which are arranged separately for each shape of screen. The DS has more of them,
    /// and less room, so it also has its own.
    /// </summary>
    public ButtonLayout GetButtons(ScreenShape shape, bool ds) => ButtonLayout.Parse(_store.GetString(ButtonsKey(shape, ds), null));

    public void SetButtons(ScreenShape shape, bool ds, ButtonLayout layout) =>
        _store.Edit()!.PutString(ButtonsKey(shape, ds), layout.ToString())!.Apply();

    /// <summary>Every choice the player has made, as text for a backup.</summary>
    public Dictionary<string, string> Export()
    {
        var settings = new Dictionary<string, string>
        {
            ["encounters"] = Encounters.ToString(),
            ["special"] = ShowSpecial.ToString(),
            ["hideGifts"] = HideGifts.ToString(),
            ["hideButtons"] = HideButtonsForController.ToString(),
        };
        foreach (string key in TextKeys)
        {
            if (_store.GetString(key, null) is { } text)
                settings[key] = text;
        }
        return settings;
    }

    /// <summary>Takes on the settings from a backup, skipping any it does not know.</summary>
    public void Import(IReadOnlyDictionary<string, string> settings)
    {
        if (Enum.TryParse(settings.GetValueOrDefault("encounters"), out EncounterList encounters) && Enum.IsDefined(encounters))
            Encounters = encounters;
        if (bool.TryParse(settings.GetValueOrDefault("special"), out bool special))
            ShowSpecial = special;
        if (bool.TryParse(settings.GetValueOrDefault("hideGifts"), out bool hideGifts))
            HideGifts = hideGifts;
        if (!bool.TryParse(settings.GetValueOrDefault("hideButtons"), out bool hide))
            return; // Made on a PC, which knows nothing of the settings below.
        HideButtonsForController = hide;
        ISharedPreferencesEditor edit = _store.Edit()!;
        foreach (string key in TextKeys)
            edit.PutString(key, settings.GetValueOrDefault(key)); // Null removes it, which means the app's own choice.
        edit.Apply();
    }

    private static readonly string[] TextKeys =
    [
        "controller", .. Enum.GetValues<ScreenShape>().SelectMany(s => new[] { ButtonsKey(s, ds: false), ButtonsKey(s, ds: true) }),
    ];

    private static string ButtonsKey(ScreenShape shape, bool ds) => shape switch
    {
        ScreenShape.Sideways => "buttonsLandscape",
        ScreenShape.Large => "buttonsLarge",
        _ => "buttonsPortrait",
    } + (ds ? "Ds" : "");
}
