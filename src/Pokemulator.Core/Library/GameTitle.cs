using System.Text;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Library;

/// <summary>Which of the main Pokemon games a file is. Randomised copies and most ROM hacks still say so at the start.</summary>
/// <param name="Order">Its place in the series.</param>
/// <param name="IsHack">Whether it is too big to be the game it says, and so is a hack made from it.</param>
public sealed record GameTitle(string Name, int Generation, int Order, bool IsHack = false)
{
    private const int LargestOriginalGbaGame = 16 * 1024 * 1024;

    // The last letter of a code is the language, so it is left out.
    private static readonly (GameConsole Console, string Code, string Name, int Generation)[] Known =
    [
        (GameConsole.GameBoy, "POKEMON RED", "Red", 1),
        (GameConsole.GameBoy, "POKEMON BLUE", "Blue", 1),
        (GameConsole.GameBoy, "POKEMON YELLOW", "Yellow", 1),
        (GameConsole.GameBoy, "POKEMON_GLD", "Gold", 2),
        (GameConsole.GameBoy, "POKEMON_SLV", "Silver", 2),
        (GameConsole.GameBoy, "PM_CRYSTAL", "Crystal", 2),
        (GameConsole.GameBoyAdvance, "AXV", "Ruby", 3),
        (GameConsole.GameBoyAdvance, "AXP", "Sapphire", 3),
        (GameConsole.GameBoyAdvance, "BPE", "Emerald", 3),
        (GameConsole.GameBoyAdvance, "BPR", "FireRed", 3),
        (GameConsole.GameBoyAdvance, "BPG", "LeafGreen", 3),
        (GameConsole.Ds, "ADA", "Diamond", 4),
        (GameConsole.Ds, "APA", "Pearl", 4),
        (GameConsole.Ds, "CPU", "Platinum", 4),
        (GameConsole.Ds, "IPK", "HeartGold", 4),
        (GameConsole.Ds, "IPG", "SoulSilver", 4),
        (GameConsole.Ds, "IRB", "Black", 5),
        (GameConsole.Ds, "IRA", "White", 5),
        (GameConsole.Ds, "IRE", "Black 2", 5),
        (GameConsole.Ds, "IRD", "White 2", 5),
    ];

    /// <summary>Returns null for any other game, and for a file that cannot be read.</summary>
    public static GameTitle? Read(string romPath)
    {
        try
        {
            using FileStream file = File.OpenRead(romPath);
            Span<byte> start = stackalloc byte[RomHeader.Length];
            int read = file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            return Find(start[..read], file.Length);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static GameTitle? Find(ReadOnlySpan<byte> start, long length)
    {
        if (RomHeader.Identify(start) is not { } console)
            return null;
        ReadOnlySpan<byte> code = start[(console switch
        {
            GameConsole.Ds => 0x0C,
            GameConsole.GameBoyAdvance => 0xAC,
            _ => 0x134,
        })..];
        for (int i = 0; i < Known.Length; i++)
        {
            (GameConsole on, string known, string name, int generation) = Known[i];
            if (on != console || !code.StartsWith(Encoding.ASCII.GetBytes(known)))
                continue;
            // Hacks as big as Unbound are not the game they were made from.
            bool isHack = console == GameConsole.GameBoyAdvance && length > LargestOriginalGbaGame;
            return new GameTitle(isHack ? $"{name} ROM hacks" : name, generation, i * 2 + (isHack ? 1 : 0), isHack);
        }
        return null;
    }
}
