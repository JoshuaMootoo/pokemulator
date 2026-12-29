using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Nds;

/// <summary>
/// A run of Thumb instructions to look for. Which registers and numbers the code uses are known, but not where it
/// is, nor where the functions it calls are.
/// </summary>
internal sealed class CodePattern(params CodePattern.Step[] steps)
{
    /// <param name="Mask">Which bits have to match.</param>
    internal readonly record struct Step(ushort Code, ushort Mask)
    {
        public static implicit operator Step(int code) => new((ushort)code, 0xFFFF);
    }

    /// <summary>The two halves of a call to some other function.</summary>
    public static readonly Step Call = new(0xF000, 0xF800), CallEnd = new(0xE800, 0xE800);

    /// <summary>A branch on this condition, to anywhere.</summary>
    public static Step Branch(int condition) => new((ushort)(0xD000 | condition << 8), 0xFF00);

    public int Length => steps.Length;

    /// <summary>Where it first is in some code from a position on, or -1.</summary>
    public int FindIn(ReadOnlySpan<ushort> code, int from = 0)
    {
        for (int start = from; start + steps.Length <= code.Length; start++)
        {
            int i = 0;
            while (i < steps.Length && (code[start + i] & steps[i].Mask) == steps[i].Code)
                i++;
            if (i == steps.Length)
                return start;
        }
        return -1;
    }
}
