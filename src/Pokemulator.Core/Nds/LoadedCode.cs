using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Nds;

/// <summary>A function that may or may not be in memory at the moment, with the instructions in it to change.</summary>
internal sealed class LoadedCode(IGameMemory memory, uint address, ushort[] original, List<int> places)
{
    private const int Sample = 32;

    /// <param name="change">Gives the new instruction for each place, from its position in the list and what it was.</param>
    public void Set(bool changed, Func<int, ushort, ushort> change)
    {
        if (!IsLoaded())
            return;
        for (int i = 0; i < places.Count; i++)
        {
            ushort was = original[places[i]], wanted = changed ? change(i, was) : was;
            uint at = address + (uint)places[i] * 2;
            if (memory.ReadU16(at) != wanted)
                memory.Write(at, [(byte)wanted, (byte)(wanted >> 8)]);
        }
    }

    /// <summary>Other programs use the same memory in turn, so check that what is there is this function.</summary>
    private bool IsLoaded()
    {
        for (int i = 0; i < Math.Min(Sample, original.Length); i++)
        {
            if (!places.Contains(i) && memory.ReadU16(address + (uint)i * 2) != original[i])
                return false;
        }
        return true;
    }
}
