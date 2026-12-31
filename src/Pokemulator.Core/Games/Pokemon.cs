using Pokemulator.Core.Sprites;

namespace Pokemulator.Core.Games;

/// <summary>What every generation knows about a Pokemon.</summary>
public abstract record Pokemon
{
    public const int NicknameLength = 10, LastLevel = 100;

    /// <summary>Stays the same through evolution, nicknaming and boxing.</summary>
    public abstract string Key { get; }
    public required int Species { get; init; }
    public required string Nickname { get; init; }
    public required bool IsEgg { get; init; }

    /// <summary>Zero for boxed Pokemon in games that do not store it for them.</summary>
    public int Level { get; init; }

    /// <summary>All it has ever gained.</summary>
    public int Experience { get; init; }
    public int Hp { get; init; }
    public int MaxHp { get; init; }

    /// <summary>Always none for boxed Pokemon.</summary>
    public Condition Condition { get; init; }
    public abstract bool IsShiny { get; }

    /// <summary>For Unown, which letter, with A as zero.</summary>
    protected virtual int Form => 0;

    /// <summary>Which picture shows it.</summary>
    public SpriteKey Sprite => new(Species, Form, IsShiny, IsEgg);
}
