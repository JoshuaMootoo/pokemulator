using Android.Content;
using Pokemulator.Core.Input;
using Pokemulator.Core.Library;
using Pokemulator.Core.Look;
using Pokemulator.Core.Reports;
using Pokemulator.Core.Tracking;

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

    /// <summary>The theme, brightness and style of the menus.</summary>
    public LookChoice Look
    {
        get => LookChoice.Parse(_store.GetString(LookKey, null));
        set => _store.Edit()!.PutString(LookKey, value.ToString())!.Apply();
    }

    /// <summary>Whether a DS game has one large screen, with the other small beside the buttons.</summary>
    public bool OneLargeScreen
    {
        get => _store.GetBoolean(OneLargeKey, true);
        set => _store.Edit()!.PutBoolean(OneLargeKey, value)!.Apply();
    }

    /// <summary>The version whose changes the player has been shown. Null before there was such a list.</summary>
    public string? SeenVersion
    {
        get => _store.GetString("seenVersion", null);
        set => _store.Edit()!.PutString("seenVersion", value)!.Apply();
    }

    /// <summary>How the first screen lists the games.</summary>
    public GameOrder Order
    {
        get => Enum.TryParse(_store.GetString(OrderKey, null), out GameOrder order) && Enum.IsDefined(order) ? order : GameOrder.Name;
        set => _store.Edit()!.PutString(OrderKey, value.ToString())!.Apply();
    }

    /// <summary>What a new run's rules are, unless others are picked for it.</summary>
    public NuzlockeRules DefaultRules
    {
        get => NuzlockeRules.Parse(_store.GetString(RulesKey, null));
        set => _store.Edit()!.PutString(RulesKey, value.ToText())!.Apply();
    }

    /// <summary>Rules the player has saved to use again.</summary>
    public IReadOnlyList<RulePreset> Presets
    {
        get => RulePreset.Parse(_store.GetString(PresetsKey, null));
        set => _store.Edit()!.PutString(PresetsKey, RulePreset.ToText(value))!.Apply();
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
            [LookKey] = Look.ToString(),
            [OneLargeKey] = OneLargeScreen.ToString(),
            [OrderKey] = Order.ToString(),
            [RulesKey] = DefaultRules.ToText(),
            [PresetsKey] = RulePreset.ToText(Presets),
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
        if (settings.GetValueOrDefault(LookKey) is { } look)
            Look = LookChoice.Parse(look);
        if (bool.TryParse(settings.GetValueOrDefault(OneLargeKey), out bool oneLarge))
            OneLargeScreen = oneLarge;
        if (Enum.TryParse(settings.GetValueOrDefault(OrderKey), out GameOrder order) && Enum.IsDefined(order))
            Order = order;
        if (settings.GetValueOrDefault(RulesKey) is { } rules)
            DefaultRules = NuzlockeRules.Parse(rules);
        if (settings.GetValueOrDefault(PresetsKey) is { } presets)
            Presets = RulePreset.Parse(presets);
        if (!bool.TryParse(settings.GetValueOrDefault("hideButtons"), out bool hide))
            return; // Made on a PC, which knows nothing of the settings below.
        HideButtonsForController = hide;
        ISharedPreferencesEditor edit = _store.Edit()!;
        foreach (string key in TextKeys)
            edit.PutString(key, settings.GetValueOrDefault(key)); // Null removes it, which means the app's own choice.
        edit.Apply();
    }

    private const string OrderKey = "gameOrder", RulesKey = "defaultRules", PresetsKey = "rulePresets", LookKey = "look", OneLargeKey = "oneLargeScreen";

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
