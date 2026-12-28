using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Gen3;

/// <summary>A trainer who sets the level cap until beaten.</summary>
public sealed record Boss(string Name, int TopLevel);

/// <summary>
/// The level caps, taken from the strongest Pokemon of each boss in the loaded ROM. The cap is the next gym
/// leader's, then the last Elite Four member's, then the Champion's once the League has been started.
/// </summary>
public static class LevelCaps
{
    private const int Gyms = 8, League = 8, Champion = 9;

    /// <summary>The bosses on each difficulty.</summary>
    internal static IReadOnlyList<Boss>[] Load(IGameMemory memory, GameLayout layout) =>
        [.. layout.Family.BossesOnOtherDifficulties.Prepend(layout.Family.Bosses).Select(b => Load(memory, layout, b))];

    private static List<Boss> Load(IGameMemory memory, GameLayout layout, int[][] trainers)
    {
        var bosses = new List<Boss>();
        foreach (int[] versions in trainers)
            bosses.Add(versions.Select(t => ReadBoss(memory, layout, t)).MaxBy(b => b.TopLevel)!);
        if (layout.Family.ChampionName is { } name)
            bosses[Champion] = bosses[Champion] with { Name = name };
        return bosses;
    }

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

    private static Boss ReadBoss(IGameMemory memory, GameLayout layout, int trainer)
    {
        const int longestParty = 6;
        uint address = layout.Trainers + (uint)(trainer * Tables.TrainerSize);
        Span<byte> name = stackalloc byte[Tables.TrainerNameLength];
        memory.Read(address + 4, name);

        // Pokemon with their own move lists take twice the space.
        uint size = (memory.ReadU8(address) & 1) != 0 ? 16u : 8u;
        uint count = Math.Min(memory.ReadU8(address + 32), (uint)longestParty);
        uint party = memory.ReadU32(address + 36);
        int top = 0;
        if (Tables.IsRom(party))
        {
            for (uint i = 0; i < count; i++)
                top = Math.Max(top, memory.ReadU8(party + i * size + 2));
        }
        return new Boss(Gen3Text.ToTitleCase(Gen3Text.Decode(name)), top is > 0 and <= 100 ? top : 100);
    }
}
