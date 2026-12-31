using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Games;

/// <summary>Reads game state out of a running game, and makes the few changes the player can ask for.</summary>
public interface IGameReader
{
    /// <summary>Names and evolutions, read from the player's own ROM.</summary>
    GameData Data { get; }

    /// <summary>Returns null while no save is loaded, or it is part way through updating its data.</summary>
    GameSnapshot? Read();

    /// <summary>Everything in the PC. Slow enough that it should not run every frame.</summary>
    IReadOnlyList<Pokemon> ReadBoxes();

    /// <summary>The full details of a Pokemon in the party or PC, or null if it is in neither.</summary>
    PokemonSheet? ReadSheet(string key);

    /// <summary>How much experience a species has when it reaches a level and the next one, or null if there is no next.</summary>
    (int Reached, int Next)? ExperienceAround(int species, int level) => null;

    /// <summary>Whether the game has all the characters in a name.</summary>
    bool CanEncode(string name);

    /// <summary>
    /// Renames a Pokemon in the party or PC. An empty name gives it back its species name. Refuses unless the player
    /// is free to walk around, because battles and menus keep their own copies of names.
    /// </summary>
    bool TryRename(string key, string name);

    /// <summary>
    /// Swaps two party members in the running game. Refuses unless the player is free to walk around, because
    /// battles, menus and conversations remember party positions.
    /// </summary>
    bool TrySwapParty(string firstKey, string secondKey);

    /// <summary>Every box in the PC, with levels, or none where Pokemon cannot be moved in and out from the app.</summary>
    IReadOnlyList<PcBox> ReadStorage() => [];

    /// <summary>
    /// Moves Pokemon between the party and the PC, leaving no gap in the party. Refuses unless the player is free to
    /// walk around. Does not check that the party that is left can fight.
    /// </summary>
    BoxMoveResult TryMove(BoxMove move) => BoxMoveResult.Busy;

    /// <summary>Whether a Pokemon in the PC has no HP. Only Gen 1 keeps that. The others heal whoever leaves the PC.</summary>
    bool IsFaintedInPc(string key) => false;

    /// <summary>
    /// Everything the game stores of a Pokemon, or null while it is using it. This is for checking that a change went
    /// well, and empty for games where nothing can go wrong.
    /// </summary>
    byte[]? ReadAtRest(string key) => [];

    /// <summary>Whether this game's menus can be tapped.</summary>
    bool HasTouchMenus => false;

    /// <summary>The menu the game is waiting on, or null if there is none or it cannot be tapped.</summary>
    OpenMenu? ReadMenu() => null;
}

internal static class SupportedGames
{
    /// <summary>Returns null when the loaded game is not one the tracker understands.</summary>
    public static (IGameReader Reader, IRuleEnforcer Enforcer)? Recognise(IGameMemory memory)
    {
        if (Gen3.GameReader.TryCreate(memory) is { } gen3)
            return (gen3, new Gen3.RuleEnforcer(memory, gen3));
        if (GameBoy.Gen1.Gen1Reader.TryCreate(memory) is { } gen1)
            return (gen1, new GameBoy.Gen1.Gen1Enforcer(memory, gen1));
        if (GameBoy.Gen2.Gen2Reader.TryCreate(memory) is { } gen2)
            return (gen2, new GameBoy.Gen2.Gen2Enforcer(memory, gen2));
        return null;
    }

    /// <summary>The same, for DS games. Their names and tables are only in the ROM file, never in memory.</summary>
    public static (IGameReader Reader, IRuleEnforcer Enforcer)? RecogniseDs(IGameMemory memory, string romPath)
    {
        try
        {
            using var rom = new Nds.NdsRom(File.OpenRead(romPath));
            if (Gen4.Gen4Reader.TryCreate(memory, rom) is { } gen4)
                return (gen4, new Gen4.Gen4Enforcer(memory, gen4, rom));
            return Gen5.Gen5Reader.TryCreate(memory, rom) is { } gen5 ? (gen5, new Gen5.Gen5Enforcer(memory, gen5, rom)) : null;
        }
        catch (Exception error) when (error is InvalidDataException or EndOfStreamException or ArgumentException or IndexOutOfRangeException)
        {
            return null; // A hack that has moved things too far to follow. It can still be played.
        }
    }
}
