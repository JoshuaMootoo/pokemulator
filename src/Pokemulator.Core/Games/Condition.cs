using System.Buffers.Binary;

namespace Pokemulator.Core.Games;

/// <summary>What lasts after a battle until it is healed.</summary>
public enum Condition
{
    None,
    Asleep,
    Poisoned,
    BadlyPoisoned,
    Burned,
    Frozen,
    Paralysed,
}

public static class Conditions
{
    /// <summary>Null for a healthy Pokemon.</summary>
    public static string? Name(this Condition condition) => condition switch
    {
        Condition.None => null,
        Condition.BadlyPoisoned => "Badly poisoned",
        _ => condition.ToString(),
    };

    /// <summary>The three letters the games show. Null for a healthy Pokemon.</summary>
    public static string? Label(this Condition condition) => condition switch
    {
        Condition.Asleep => "SLP",
        Condition.Poisoned or Condition.BadlyPoisoned => "PSN",
        Condition.Burned => "BRN",
        Condition.Frozen => "FRZ",
        Condition.Paralysed => "PAR",
        _ => null,
    };

    /// <summary>How the first four generations store it.</summary>
    internal static Condition FromFlags(byte status) => status switch
    {
        _ when (status & 0x07) != 0 => Condition.Asleep, // How many turns are left.
        _ when (status & 0x80) != 0 => Condition.BadlyPoisoned,
        _ when (status & 0x08) != 0 => Condition.Poisoned,
        _ when (status & 0x10) != 0 => Condition.Burned,
        _ when (status & 0x20) != 0 => Condition.Frozen,
        _ when (status & 0x40) != 0 => Condition.Paralysed,
        _ => Condition.None,
    };

    /// <summary>How the fifth generation stores it.</summary>
    internal static Condition FromNumber(byte status) => status switch
    {
        1 => Condition.Paralysed,
        2 => Condition.Asleep,
        3 => Condition.Frozen,
        4 => Condition.Burned,
        5 => Condition.Poisoned,
        _ => Condition.None,
    };

    /// <summary>How many bytes <see cref="FromBattle"/> needs.</summary>
    internal const int BattleSize = 5 * 4;

    /// <summary>How the fifth generation keeps it during a battle: a number for each condition, in order, that is zero without it.</summary>
    internal static Condition FromBattle(ReadOnlySpan<byte> numbers)
    {
        const byte poisoned = 5;
        const uint kind = 7; // What is above it counts the turns, which only bad poison does.
        for (byte condition = 1; condition <= poisoned; condition++)
        {
            uint number = BinaryPrimitives.ReadUInt32LittleEndian(numbers[((condition - 1) * 4)..]);
            if (number != 0)
                return condition == poisoned && number > kind ? Condition.BadlyPoisoned : FromNumber(condition);
        }
        return Condition.None;
    }
}
