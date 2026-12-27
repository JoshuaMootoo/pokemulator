namespace Pokemulator.Core.Emulation;

/// <summary>Read-only view of the emulated GBA address space.</summary>
public interface IGameMemory
{
    void Read(uint address, Span<byte> destination);
}

public static class GameMemoryExtensions
{
    public static byte ReadU8(this IGameMemory memory, uint address)
    {
        Span<byte> buffer = stackalloc byte[1];
        memory.Read(address, buffer);
        return buffer[0];
    }

    public static ushort ReadU16(this IGameMemory memory, uint address)
    {
        Span<byte> buffer = stackalloc byte[2];
        memory.Read(address, buffer);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(buffer);
    }

    public static uint ReadU32(this IGameMemory memory, uint address)
    {
        Span<byte> buffer = stackalloc byte[4];
        memory.Read(address, buffer);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(buffer);
    }
}
