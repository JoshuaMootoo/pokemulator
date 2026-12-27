namespace Pokemulator.Core.Emulation;

/// <summary>The emulated GBA address space, seen between frames.</summary>
public interface IGameMemory
{
    void Read(uint address, Span<byte> destination);
    void Write(uint address, ReadOnlySpan<byte> data);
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
