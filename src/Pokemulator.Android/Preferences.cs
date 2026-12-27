using Android.Content;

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
}
