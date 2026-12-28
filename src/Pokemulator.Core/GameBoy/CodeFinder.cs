using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.GameBoy;

/// <summary>Finds places in a game's code by what they do, so nothing is changed unless it looks as expected.</summary>
internal static class CodeFinder
{
    /// <summary>Stands for a byte that can be anything.</summary>
    public const int Any = -1;

    /// <summary>The address of the only place in a stretch of code that matches, or null if there is none or more than one.</summary>
    public static uint? FindOnly(this IGameMemory memory, uint start, int length, params int[] pattern)
    {
        var code = new byte[length];
        memory.Read(start, code);
        int[] matches = [.. Enumerable.Range(0, length - pattern.Length + 1).Where(i => pattern.Index().All(p => p.Item == Any || p.Item == code[i + p.Index]))];
        return matches.Length == 1 ? start + (uint)matches[0] : null;
    }

    /// <summary>Finds room for new code at the end of a bank, or returns null if the bank is full.</summary>
    public static uint? FindRoom(this IGameMemory memory, uint anyAddressInBank, int length)
    {
        const uint bankEnd = 0x8000;
        uint start = (anyAddressInBank & 0xFFFF0000) | (bankEnd - (uint)length);
        // Look a little further back too, so as not to write over the end of something that finishes with zeros.
        const int margin = 16;
        var space = new byte[length + margin];
        memory.Read(start - margin, space);
        return space.AsSpan().ContainsAnyExcept((byte)0) ? null : start;
    }

    public static byte Low(uint address) => (byte)address;
    public static byte High(uint address) => (byte)(address >> 8);
}
