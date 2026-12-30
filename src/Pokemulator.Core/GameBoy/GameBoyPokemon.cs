using System.Buffers.Binary;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.GameBoy;

/// <summary>A Pokemon from one of the Game Boy or Game Boy Color games.</summary>
internal sealed record GameBoyPokemon : Pokemon
{
    /// <summary>Attack, Defense, Speed and Special, four bits each. These never change.</summary>
    public required ushort Dvs { get; init; }
    public required ushort OriginalTrainerId { get; init; }

    /// <summary>From <see cref="GameData.LineOf"/>.</summary>
    public required int EvolutionLine { get; init; }
    public required bool CanBeShiny { get; init; }

    /// <remarks>These games keep no unique number, so two of the same line could in theory match, about once in 65,536.</remarks>
    public override string Key => $"{Dvs:X4}-{OriginalTrainerId:X4}-{EvolutionLine}";

    public override bool IsShiny => CanBeShiny && (Dvs & 0x2FFF) == 0x2AAA;

    protected override int Form
    {
        get
        {
            const int unown = 201;
            return CanBeShiny && Species == unown ? ((Dvs >> 13 & 3) << 6 | (Dvs >> 9 & 3) << 4 | (Dvs >> 5 & 3) << 2 | Dvs >> 1 & 3) / 10 : 0;
        }
    }
}

/// <summary>Where each generation keeps things inside the block of data for one Pokemon.</summary>
internal sealed record PokemonShape
{
    public required int PartySize { get; init; }
    public required int BoxSize { get; init; }
    public required int Moves { get; init; }
    public required int TrainerId { get; init; }
    public required int Experience { get; init; }
    public required int StatExperience { get; init; }
    public required int Dvs { get; init; }
    public required int Pp { get; init; }
    public required int BoxLevel { get; init; }

    // Only in the party
    public required int Level { get; init; }
    public required int Status { get; init; }
    public required int Hp { get; init; }

    /// <summary>Followed by the other stats.</summary>
    public required int MaxHp { get; init; }

    public static readonly PokemonShape Gen1 = new()
    {
        PartySize = 44, BoxSize = 33, BoxLevel = 3, Moves = 8, TrainerId = 12, Experience = 14, StatExperience = 17,
        Dvs = 27, Pp = 29, Level = 33, Status = 4, Hp = 1, MaxHp = 34,
    };

    public static readonly PokemonShape Gen2 = new()
    {
        PartySize = 48, BoxSize = 32, BoxLevel = 31, Moves = 2, TrainerId = 6, Experience = 8, StatExperience = 11,
        Dvs = 21, Pp = 23, Level = 31, Status = 32, Hp = 34, MaxHp = 36,
    };
}

/// <summary>
/// The party or a PC box: how many there are, a list of species, then every Pokemon, every trainer's name and every nickname.
/// </summary>
internal readonly record struct PokemonList(uint Address, int Capacity, int PokemonSize)
{
    public const int NameSize = 11;

    public uint SpeciesOf(int slot) => Address + 1 + (uint)slot;
    public uint PokemonAt(int slot) => Address + 2 + (uint)(Capacity + slot * PokemonSize);
    public uint TrainerNameOf(int slot) => PokemonAt(Capacity) + (uint)(slot * NameSize);
    public uint NicknameOf(int slot) => PokemonAt(Capacity) + (uint)((Capacity + slot) * NameSize);
}

/// <summary>The sums the games do.</summary>
internal static class Formulas
{
    public const int MaxLevel = 100;

    /// <summary>The DV of a stat, counted as the games do: HP, Attack, Defense, Speed, Special. HP comes from the others.</summary>
    public static int Dv(ushort dvs, int stat) => stat == 0
        ? (dvs >> 12 & 1) << 3 | (dvs >> 8 & 1) << 2 | (dvs >> 4 & 1) << 1 | dvs & 1
        : dvs >> (4 - stat) * 4 & 15;

    public static int Stat(bool isHp, int baseStat, int dv, int statExperience, int level)
    {
        int bonus = Math.Min(255, (int)Math.Ceiling(Math.Sqrt(statExperience)));
        return ((baseStat + dv) * 2 + bonus / 4) * level / 100 + (isHp ? level + 10 : 5);
    }

    /// <summary>The experience needed for a level, from the four bytes that describe a growth rate.</summary>
    public static int Experience(ReadOnlySpan<byte> growth, int level)
    {
        int squared = (growth[1] & 0x7F) * level * level;
        return level * level * level * (growth[0] >> 4) / (growth[0] & 15) + (growth[1] > 0x7F ? -squared : squared) + growth[2] * level - growth[3];
    }

    public static int ReadExperience(ReadOnlySpan<byte> pokemon) =>
        pokemon[0] << 16 | BinaryPrimitives.ReadUInt16BigEndian(pokemon[1..]);

    public static string? StatusName(byte status) => status switch
    {
        _ when (status & 0x07) != 0 => "Asleep",
        _ when (status & 0x08) != 0 => "Poisoned",
        _ when (status & 0x10) != 0 => "Burned",
        _ when (status & 0x20) != 0 => "Frozen",
        _ when (status & 0x40) != 0 => "Paralysed",
        _ => null,
    };
}
