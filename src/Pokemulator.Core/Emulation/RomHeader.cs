using System.Buffers.Binary;

namespace Pokemulator.Core.Emulation;

public enum GameConsole
{
    /// <summary>The original Game Boy and the Game Boy Color.</summary>
    GameBoy,
    GameBoyAdvance,
    Ds,
}

/// <summary>Tells what a file is from its first bytes, using the same checks the consoles make before starting a game.</summary>
public static class RomHeader
{
    /// <summary>How much of the file <see cref="Identify(ReadOnlySpan{byte})"/> needs.</summary>
    public const int Length = 0x200;

    /// <summary>Returns null if it is not a game for any of the consoles.</summary>
    public static GameConsole? Identify(ReadOnlySpan<byte> start)
    {
        if (start.Length < Length)
            return null;
        if (start[0xB2] == 0x96)
            return GameConsole.GameBoyAdvance;
        const int title = 0x134, titleChecksum = 0x14D;
        byte sum = 0;
        foreach (byte value in start[title..titleChecksum])
            sum = (byte)(sum - value - 1);
        const int dsChecksum = 0x15E;
        if (BinaryPrimitives.ReadUInt16LittleEndian(start[dsChecksum..]) == Crc16(start[..dsChecksum]))
            return GameConsole.Ds;
        return sum == start[titleChecksum] ? GameConsole.GameBoy : null;
    }

    public static GameConsole? Identify(string path)
    {
        Span<byte> start = stackalloc byte[Length];
        using FileStream file = File.OpenRead(path);
        int read = file.ReadAtLeast(start, Length, throwOnEndOfStream: false);
        return Identify(start[..read]);
    }

    private static ushort Crc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
                crc = (ushort)((crc & 1) != 0 ? (crc >> 1) ^ 0xA001 : crc >> 1);
        }
        return crc;
    }
}
