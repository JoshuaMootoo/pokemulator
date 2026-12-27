using Android.Content;
using Pokemulator.Core.Input;

namespace Pokemulator.Android;

internal enum EncounterList
{
    /// <summary>Every area in the game.</summary>
    All,

    /// <summary>Areas appear once the player has been there.</summary>
    Visited,

    /// <summary>Only what the player has already met.</summary>
    Hidden,
}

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

    /// <summary>The on-screen buttons, which are arranged separately for each way of holding the phone.</summary>
    public ButtonLayout GetButtons(bool landscape) => ButtonLayout.Parse(_store.GetString(ButtonsKey(landscape), null));

    public void SetButtons(bool landscape, ButtonLayout layout) =>
        _store.Edit()!.PutString(ButtonsKey(landscape), layout.ToString())!.Apply();

    private static string ButtonsKey(bool landscape) => landscape ? "buttonsLandscape" : "buttonsPortrait";
}
