using System.Buffers.Binary;

namespace Pokemulator.Core.Gen3;

/// <summary>How a game stores Pokemon.</summary>
/// <param name="Encrypted">Whether the data is encrypted and shuffled, with a checksum.</param>
/// <param name="ShinyValues">How many of the 65,536 possible values are shiny.</param>
internal sealed record PokemonFormat(bool Encrypted = true, int SpeciesCount = 412, int ShinyValues = 8);

/// <summary>A Pokemon decoded from the game's 80-byte (boxed) or 100-byte (party) format.</summary>
public sealed record Gen3Pokemon
{
    public const int BoxSize = 80;
    public const int PartySize = 100;
    internal const int PackedSize = 58;
    public const int NicknameLength = 10;
    internal const int NicknameOffset = 8;

    private const int DataOffset = 32;
    private const int BlockSize = 12;
    internal const int BlocksSize = BlockSize * 4;
    internal const int AttacksBlock = BlockSize;
    internal const int EffortBlock = BlockSize * 2;
    internal const int MiscBlock = BlockSize * 3;
    private const int Shedinja = 303;
    private static readonly PokemonFormat Original = new();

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
            return ((mixed >> 16) ^ (mixed & 0xFFFF)) < ShinyValues;
        }
    }

    internal int ShinyValues { get; init; } = 8;

    /// <summary>Stays the same through evolution, nicknaming and boxing.</summary>
    /// <remarks>Shedinja is created as a copy of the Ninjask it came from, so it needs its own key.</remarks>
    public string Key => $"{Personality:X8}-{OriginalTrainerId:X8}{(Species == Shedinja ? "-S" : "")}";

    public static bool IsEmpty(ReadOnlySpan<byte> data) => !data[..BoxSize].ContainsAnyExcept((byte)0);

    /// <summary>Decodes the original games' format.</summary>
    public static bool TryDecode(ReadOnlySpan<byte> data, out Gen3Pokemon? pokemon) => TryDecode(data, Original, out pokemon);

    /// <summary>Returns false when the data does not add up, for example while the game is still writing it.</summary>
    internal static bool TryDecode(ReadOnlySpan<byte> data, PokemonFormat format, out Gen3Pokemon? pokemon)
    {
        pokemon = null;
        Span<byte> blocks = stackalloc byte[BlocksSize];
        if (!TryReadBlocks(data, format, blocks))
            return false;

        int species = BinaryPrimitives.ReadUInt16LittleEndian(blocks);
        uint ivsAndFlags = BinaryPrimitives.ReadUInt32LittleEndian(blocks[(MiscBlock + 4)..]);
        if (species == 0 || species >= format.SpeciesCount)
            return false;

        bool inParty = data.Length >= PartySize;
        if (!format.Encrypted && inParty && data[84] is 0 or > 100)
            return false; // Without a checksum, this catches a Pokemon that is half written.

        pokemon = new Gen3Pokemon
        {
            Personality = BinaryPrimitives.ReadUInt32LittleEndian(data),
            OriginalTrainerId = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]),
            ShinyValues = format.ShinyValues,
            Species = species,
            Nickname = Gen3Text.Decode(data.Slice(NicknameOffset, NicknameLength)),
            IsEgg = (ivsAndFlags & (1u << 30)) != 0,
            Level = inParty ? data[84] : 0,
            Hp = inParty ? BinaryPrimitives.ReadUInt16LittleEndian(data[86..]) : 0,
            MaxHp = inParty ? BinaryPrimitives.ReadUInt16LittleEndian(data[88..]) : 0,
        };
        return true;
    }

    /// <summary>Reads the four data blocks in growth, attacks, effort, misc order.</summary>
    internal static bool TryReadBlocks(ReadOnlySpan<byte> data, PokemonFormat format, Span<byte> blocks)
    {
        if (format.Encrypted)
            return TryDecrypt(data, blocks);
        data.Slice(DataOffset, BlocksSize).CopyTo(blocks);
        return true;
    }

    /// <summary>
    /// Spreads out the 58-byte form that some ROM hacks use for boxed Pokemon into the usual 80 bytes, not encrypted.
    /// That form leaves out how much PP each move has left.
    /// </summary>
    internal static void Expand(ReadOnlySpan<byte> packed, Span<byte> data)
    {
        const int headerSize = 28, growthSize = 11, moves = 39, effort = 44, effortSize = 6, misc = 50, miscSize = 8;
        data.Clear();
        Span<byte> blocks = data.Slice(DataOffset, BlocksSize);
        packed[..headerSize].CopyTo(data);
        packed.Slice(headerSize, growthSize).CopyTo(blocks);
        packed.Slice(effort, effortSize).CopyTo(blocks[EffortBlock..]);
        packed.Slice(misc, miscSize).CopyTo(blocks[MiscBlock..]);

        // Four moves of ten bits each, one straight after the other.
        ulong all = BinaryPrimitives.ReadUInt32LittleEndian(packed[moves..]) | ((ulong)packed[moves + 4] << 32);
        for (int i = 0; i < 4; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(blocks[(AttacksBlock + i * 2)..], (ushort)((all >> (i * 10)) & 0x3FF));
    }

    private static bool TryDecrypt(ReadOnlySpan<byte> data, Span<byte> blocks)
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
