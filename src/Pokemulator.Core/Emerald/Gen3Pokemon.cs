using System.Buffers.Binary;

namespace Pokemulator.Core.Emerald;

/// <summary>A Pokemon decoded from the game's encrypted 80-byte (boxed) or 100-byte (party) format.</summary>
public sealed record Gen3Pokemon
{
    public const int BoxSize = 80;
    public const int PartySize = 100;
    public const int NicknameLength = 10;
    internal const int NicknameOffset = 8;

    private const int DataOffset = 32;
    private const int BlockSize = 12;
    internal const int BlocksSize = BlockSize * 4;
    internal const int AttacksBlock = BlockSize;
    internal const int EffortBlock = BlockSize * 2;
    internal const int MiscBlock = BlockSize * 3;
    private const int Shedinja = 303;

    // The four data blocks are shuffled by personality % 24. Each entry gives, for that ordering,
    // the positions of the growth, attacks, effort and misc blocks.
    private static readonly string[] BlockOrder =
    [
        "0123", "0132", "0213", "0312", "0231", "0321", "1023", "1032", "2013", "3012", "2031", "3021",
        "1203", "1302", "2103", "3102", "2301", "3201", "1230", "1320", "2130", "3120", "2310", "3210",
    ];

    public required uint Personality { get; init; }
    public required uint OriginalTrainerId { get; init; }
    public required int Species { get; init; }
    public required string Nickname { get; init; }
    public required bool IsEgg { get; init; }

    /// <summary>Zero for boxed Pokemon, which do not store a level.</summary>
    public int Level { get; init; }
    public int Hp { get; init; }
    public int MaxHp { get; init; }

    public bool IsShiny
    {
        get
        {
            uint mixed = OriginalTrainerId ^ Personality;
            return ((mixed >> 16) ^ (mixed & 0xFFFF)) < 8;
        }
    }

    /// <summary>Stays the same through evolution, nicknaming and boxing.</summary>
    /// <remarks>Shedinja is created as a copy of the Ninjask it came from, so it needs its own key.</remarks>
    public string Key => $"{Personality:X8}-{OriginalTrainerId:X8}{(Species == Shedinja ? "-S" : "")}";

    public static bool IsEmpty(ReadOnlySpan<byte> data) => !data[..BoxSize].ContainsAnyExcept((byte)0);

    /// <summary>Returns false when the checksum does not match, for example while the game is still writing it.</summary>
    public static bool TryDecode(ReadOnlySpan<byte> data, out Gen3Pokemon? pokemon)
    {
        pokemon = null;
        Span<byte> blocks = stackalloc byte[BlocksSize];
        if (!TryDecrypt(data, blocks))
            return false;

        int species = BinaryPrimitives.ReadUInt16LittleEndian(blocks);
        uint ivsAndFlags = BinaryPrimitives.ReadUInt32LittleEndian(blocks[(MiscBlock + 4)..]);
        if (species is 0 or >= EmeraldAddresses.SpeciesCount)
            return false;

        bool inParty = data.Length >= PartySize;
        pokemon = new Gen3Pokemon
        {
            Personality = BinaryPrimitives.ReadUInt32LittleEndian(data),
            OriginalTrainerId = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]),
            Species = species,
            Nickname = Gen3Text.Decode(data.Slice(NicknameOffset, NicknameLength)),
            IsEgg = (ivsAndFlags & (1u << 30)) != 0,
            Level = inParty ? data[84] : 0,
            Hp = inParty ? BinaryPrimitives.ReadUInt16LittleEndian(data[86..]) : 0,
            MaxHp = inParty ? BinaryPrimitives.ReadUInt16LittleEndian(data[88..]) : 0,
        };
        return true;
    }

    /// <summary>Decrypts the four data blocks and puts them in growth, attacks, effort, misc order.</summary>
    internal static bool TryDecrypt(ReadOnlySpan<byte> data, Span<byte> blocks)
    {
        uint personality = BinaryPrimitives.ReadUInt32LittleEndian(data);
        uint key = personality ^ BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        string order = BlockOrder[personality % 24];
        ushort checksum = 0;
        for (int block = 0; block < 4; block++)
        {
            int source = DataOffset + (order[block] - '0') * BlockSize;
            for (int i = 0; i < BlockSize; i += 4)
            {
                uint word = BinaryPrimitives.ReadUInt32LittleEndian(data[(source + i)..]) ^ key;
                BinaryPrimitives.WriteUInt32LittleEndian(blocks[(block * BlockSize + i)..], word);
                checksum += (ushort)word;
                checksum += (ushort)(word >> 16);
            }
        }
        return checksum == BinaryPrimitives.ReadUInt16LittleEndian(data[28..]);
    }
}
