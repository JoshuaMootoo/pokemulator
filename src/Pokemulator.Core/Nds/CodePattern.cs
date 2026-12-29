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

    /// <summary>The same branch forwards, taken whatever the condition.</summary>
    public static ushort Always(ushort branch) => (ushort)(0xE000 | (branch & 0x7F));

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

    /// <summary>Where it is in some code, or null unless it is there exactly once.</summary>
    public int? FindOnce(ReadOnlySpan<ushort> code) => FindIn(code) is >= 0 and int at && FindIn(code, at + 1) < 0 ? at : null;

    /// <summary>Finds it in a piece of program, to change some of its instructions while that is in memory.</summary>
    /// <param name="start">Where the piece of program goes in memory.</param>
    /// <param name="places">Their positions in the pattern.</param>
    public LoadedCode? Load(IGameMemory memory, uint start, ReadOnlySpan<ushort> code, params int[] places) =>
        FindOnce(code) is { } at ? new LoadedCode(memory, start + (uint)at * 2, code.Slice(at, Length).ToArray(), [.. places]) : null;
}
