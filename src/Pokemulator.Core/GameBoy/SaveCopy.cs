using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.GameBoy;

/// <summary>One stretch of memory the game copies into the save.</summary>
internal readonly record struct SaveCopy(uint From, uint To, int Length)
{
    public void Run(IGameMemory memory)
    {
        var data = new byte[Length];
        memory.Read(From, data);
        memory.Write(To, data);
    }
}
