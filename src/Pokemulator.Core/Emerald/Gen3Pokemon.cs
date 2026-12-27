using System.Buffers.Binary;

namespace Pokemulator.Core.Emerald;

/// <summary>A Pokemon decoded from the game's encrypted 80-byte (boxed) or 100-byte (party) format.</summary>
public sealed record Gen3Pokemon
{
    public const int BoxSize = 80;
    public const int PartySize = 100;

    private const int DataOffset = 32;
    private const int BlockSize = 12;
    private const int Shedinja = 303;

    // The four data blocks are shuffled by personality % 24. Each entry gives, for that
    // ordering, the position of the growth block (species) and the misc block (egg flag).
    private static readonly (byte Growth, byte Misc)[] BlockOrder =
    [
        (0, 3), (0, 2), (0, 3), (0, 2), (0, 1), (0, 1),
        (1, 3), (1, 2), (2, 3), (3, 2), (2, 1), (3, 1),
        (1, 3), (1, 2), (2, 3), (3, 2), (2, 1), (3, 1),
        (1, 0), (1, 0), (2, 0), (3, 0), (2, 0), (3, 0),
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
        uint personality = BinaryPrimitives.ReadUInt32LittleEndian(data);
        uint trainerId = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        uint key = personality ^ trainerId;

        Span<byte> blocks = stackalloc byte[BlockSize * 4];
        ushort checksum = 0;
        for (int i = 0; i < blocks.Length; i += 4)
        {
            uint word = BinaryPrimitives.ReadUInt32LittleEndian(data[(DataOffset + i)..]) ^ key;
            BinaryPrimitives.WriteUInt32LittleEndian(blocks[i..], word);
            checksum += (ushort)word;
            checksum += (ushort)(word >> 16);
        }
        if (checksum != BinaryPrimitives.ReadUInt16LittleEndian(data[28..]))
            return false;

        (byte growthPosition, byte miscPosition) = BlockOrder[personality % 24];
        int species = BinaryPrimitives.ReadUInt16LittleEndian(blocks[(growthPosition * BlockSize)..]);
        uint ivsAndFlags = BinaryPrimitives.ReadUInt32LittleEndian(blocks[(miscPosition * BlockSize + 4)..]);
        if (species is 0 or >= EmeraldAddresses.SpeciesCount)
            return false;

        bool inParty = data.Length >= PartySize;
        pokemon = new Gen3Pokemon
        {
            Personality = personality,
            OriginalTrainerId = trainerId,
            Species = species,
            Nickname = Gen3Text.Decode(data.Slice(8, 10)),
            IsEgg = (ivsAndFlags & (1u << 30)) != 0,
            Level = inParty ? data[84] : 0,
            Hp = inParty ? BinaryPrimitives.ReadUInt16LittleEndian(data[86..]) : 0,
            MaxHp = inParty ? BinaryPrimitives.ReadUInt16LittleEndian(data[88..]) : 0,
        };
        return true;
    }
}
