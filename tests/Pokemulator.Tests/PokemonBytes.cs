using System.Buffers.Binary;

namespace Pokemulator.Tests;

/// <summary>Writes Pokemon in the game's encrypted format, separately from the decoder it tests.</summary>
internal static class PokemonBytes
{
    // For each personality % 24, where the growth, attacks, condition and misc blocks go.
    private static readonly string[] Layouts =
    [
        "0123", "0132", "0213", "0312", "0231", "0321", "1023", "1032", "2013", "3012", "2031", "3021",
        "1203", "1302", "2103", "3102", "2301", "3201", "1230", "1320", "2130", "3120", "2310", "3210",
    ];

    public static byte[] Make(uint personality, uint trainerId, int species, string nickname, int level = 5,
        int hp = 20, int maxHp = 20, bool egg = false)
    {
        var data = new byte[100];
        BinaryPrimitives.WriteUInt32LittleEndian(data, personality);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), trainerId);
        FakeEmeraldRom.Encode(nickname, 10).CopyTo(data, 8);

        string layout = Layouts[personality % 24];
        Span<byte> blocks = data.AsSpan(32, 48);
        blocks.Fill(0x11); // So that reading the wrong block gives a wrong answer.
        BinaryPrimitives.WriteUInt16LittleEndian(blocks[((layout[0] - '0') * 12)..], (ushort)species);
        BinaryPrimitives.WriteUInt32LittleEndian(blocks[((layout[3] - '0') * 12 + 4)..], egg ? 1u << 30 : 0);

        ushort checksum = 0;
        for (int i = 0; i < 48; i += 2)
            checksum += BinaryPrimitives.ReadUInt16LittleEndian(blocks[i..]);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(28), checksum);
        for (int i = 0; i < 48; i += 4)
        {
            uint word = BinaryPrimitives.ReadUInt32LittleEndian(blocks[i..]);
            BinaryPrimitives.WriteUInt32LittleEndian(blocks[i..], word ^ personality ^ trainerId);
        }

        data[84] = (byte)level;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(86), (ushort)hp);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(88), (ushort)maxHp);
        return data;
    }
}
