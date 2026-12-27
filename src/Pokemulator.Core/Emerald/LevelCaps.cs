using Pokemulator.Core.Emulation;
using A = Pokemulator.Core.Emerald.EmeraldAddresses;

namespace Pokemulator.Core.Emerald;

/// <summary>A trainer who sets the level cap until beaten.</summary>
public sealed record Boss(string Name, int TopLevel);

/// <summary>
/// The level caps, taken from the strongest Pokemon of each boss in the loaded ROM. The cap is the next gym
/// leader's, then the last Elite Four member's, then the Champion's once the League has been started.
/// </summary>
public static class LevelCaps
{
    // Roxanne, Brawly, Wattson, Flannery, Norman, Winona, Tate and Liza, Juan, Drake, Wallace
    private static readonly int[] Trainers = [265, 266, 267, 268, 269, 270, 271, 272, 264, 335];
    private const int Gyms = 8, League = 8, Champion = 9;

    internal static IReadOnlyList<Boss> Load(IGameMemory memory) => [.. Trainers.Select(t => ReadBoss(memory, t))];

    /// <summary>Which boss is next, or null once the Champion is beaten.</summary>
    internal static int? NextBoss(byte badges, bool leagueStarted, bool gameCleared)
    {
        for (int gym = 0; gym < Gyms; gym++)
        {
            if ((badges & (1 << gym)) == 0)
                return gym;
        }
        return gameCleared ? null : leagueStarted ? Champion : League;
    }

    private static Boss ReadBoss(IGameMemory memory, int trainer)
    {
        const int longestParty = 6;
        uint address = A.Trainers + (uint)(trainer * A.TrainerSize);
        Span<byte> name = stackalloc byte[A.TrainerNameLength];
        memory.Read(address + 4, name);

        // Pokemon with their own move lists take twice the space.
        uint size = (memory.ReadU8(address) & 1) != 0 ? 16u : 8u;
        uint count = Math.Min(memory.ReadU8(address + 32), (uint)longestParty);
        uint party = memory.ReadU32(address + 36);
        int top = 0;
        if (party is >= 0x08000000 and < 0x0A000000)
        {
            for (uint i = 0; i < count; i++)
                top = Math.Max(top, memory.ReadU8(party + i * size + 2));
        }
        return new Boss(Gen3Text.ToTitleCase(Gen3Text.Decode(name)), top is > 0 and <= 100 ? top : 100);
    }
}
