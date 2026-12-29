using System.Buffers.Binary;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Gen4;

/// <summary>A Pokemon decoded from the 136-byte (boxed) or 236-byte (party) format of the Gen 4 games.</summary>
public sealed record Gen4Pokemon : Pokemon
{
    public const int BoxSize = 136;
    public const int PartySize = 236;
    internal const int SpeciesCount = 494;

    // The decrypted form keeps the same places, with the four blocks in their natural order.
    internal const int Growth = 8, Moves = Growth + BlockSize, Names = Moves + BlockSize, Origins = Names + BlockSize;
    internal const int HpOffset = 0x8E;

    private const int BlockSize = 32;
    private const int FlagsOffset = 4, ChecksumOffset = 6;
    private const int IvsOffset = Moves + 0x10;
    private const uint EggFlag = 1u << 30, NicknamedFlag = 1u << 31;
    private const ushort PartyIsPlain = 1, BoxIsPlain = 2, IsBroken = 4;
    private const int NicknameSize = (NicknameLength + 1) * 2;
    private const int ShinyValues = 8, Shedinja = 292;

    // For each ordering, the positions of the four blocks.
    private static readonly string[] BlockOrder =
    [
        "0123", "0132", "0213", "0312", "0231", "0321", "1023", "1032", "2013", "3012", "2031", "3021",
        "1203", "1302", "2103", "3102", "2301", "3201", "1230", "1320", "2130", "3120", "2310", "3210",
    ];

    public required uint Personality { get; init; }
    public required uint OriginalTrainerId { get; init; }

    public override bool IsShiny
    {
        get
        {
            uint mixed = OriginalTrainerId ^ Personality;
            return ((mixed >> 16) ^ (mixed & 0xFFFF)) < ShinyValues;
        }
    }

    /// <remarks>Shedinja is created as a copy of the Ninjask it came from, so it needs its own key.</remarks>
    public override string Key => $"{Personality:X8}-{OriginalTrainerId:X8}{(Species == Shedinja ? "-S" : "")}";

    /// <summary>Returns false for an empty place, and when the data does not add up because the game is still writing it.</summary>
    public static bool TryDecode(ReadOnlySpan<byte> data, out Gen4Pokemon? pokemon)
    {
        Span<byte> plain = stackalloc byte[data.Length >= PartySize ? PartySize : BoxSize];
        return TryDecode(data, plain, out pokemon);
    }

    /// <summary>The same, also giving the decrypted data.</summary>
    internal static bool TryDecode(ReadOnlySpan<byte> data, Span<byte> plain, out Gen4Pokemon? pokemon)
    {
        pokemon = null;
        if (!TryDecrypt(data, plain))
            return false;
        int species = BinaryPrimitives.ReadUInt16LittleEndian(plain[Growth..]);
        bool inParty = plain.Length >= PartySize;
        if (species is 0 or >= SpeciesCount || (inParty && plain[0x8C] is 0 or > 100))
            return false;
        pokemon = new Gen4Pokemon
        {
            Personality = BinaryPrimitives.ReadUInt32LittleEndian(plain),
            OriginalTrainerId = BinaryPrimitives.ReadUInt32LittleEndian(plain[(Growth + 4)..]),
            Species = species,
            Nickname = Gen4Text.Decode(plain.Slice(Names, NicknameSize)),
            IsEgg = (BinaryPrimitives.ReadUInt32LittleEndian(plain[IvsOffset..]) & EggFlag) != 0,
            Level = inParty ? plain[0x8C] : 0,
            Hp = inParty ? BinaryPrimitives.ReadUInt16LittleEndian(plain[HpOffset..]) : 0,
            MaxHp = inParty ? BinaryPrimitives.ReadUInt16LittleEndian(plain[(HpOffset + 2)..]) : 0,
        };
        return true;
    }

    /// <summary>Changes the nickname in place, or refuses if the game is part way through using this Pokemon.</summary>
    /// <param name="nicknamed">Whether it is a name of its own and not its species name.</param>
    internal static bool TryRename(Span<byte> data, ReadOnlySpan<byte> encodedName, bool nicknamed)
    {
        Span<byte> plain = stackalloc byte[BoxSize];
        if (encodedName.Length >= NicknameSize || (BinaryPrimitives.ReadUInt16LittleEndian(data[FlagsOffset..]) & (PartyIsPlain | BoxIsPlain)) != 0
            || !TryDecrypt(data[..BoxSize], plain))
            return false;
        Span<byte> name = plain.Slice(Names, NicknameSize);
        name.Fill(0xFF);
        encodedName.CopyTo(name);
        uint ivs = BinaryPrimitives.ReadUInt32LittleEndian(plain[IvsOffset..]);
        BinaryPrimitives.WriteUInt32LittleEndian(plain[IvsOffset..], nicknamed ? ivs | NicknamedFlag : ivs & ~NicknamedFlag);
        Encrypt(plain, data);
        return true;
    }

    /// <summary>What to store in place of the HP so that the game reads it as zero, or null if it already does.</summary>
    internal static ushort? FaintedHp(ReadOnlySpan<byte> data)
    {
        if ((BinaryPrimitives.ReadUInt16LittleEndian(data[FlagsOffset..]) & PartyIsPlain) != 0)
            return null; // The game is using it this instant. It can wait a moment.
        uint key = BinaryPrimitives.ReadUInt32LittleEndian(data);
        ushort zero = 0;
        for (int i = BoxSize; i <= HpOffset; i += 2)
            zero = NextKey(ref key);
        return BinaryPrimitives.ReadUInt16LittleEndian(data[HpOffset..]) == zero ? null : zero;
    }

    private static bool TryDecrypt(ReadOnlySpan<byte> data, Span<byte> plain)
    {
        uint personality = BinaryPrimitives.ReadUInt32LittleEndian(data);
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(data[FlagsOffset..]);
        ushort checksum = BinaryPrimitives.ReadUInt16LittleEndian(data[ChecksumOffset..]);
        if ((flags & IsBroken) != 0)
            return false;

        data[..Growth].CopyTo(plain);
        Span<byte> shuffled = stackalloc byte[BlockSize * 4];
        data.Slice(Growth, shuffled.Length).CopyTo(shuffled);
        if ((flags & BoxIsPlain) == 0)
            ApplyKey(shuffled, checksum);
        ushort sum = 0;
        for (int i = 0; i < shuffled.Length; i += 2)
            sum += BinaryPrimitives.ReadUInt16LittleEndian(shuffled[i..]);
        // While the game has it open, the checksum is only brought up to date at the end.
        if (sum != checksum && (flags & BoxIsPlain) == 0)
            return false;

        string order = OrderFor(personality);
        for (int block = 0; block < 4; block++)
            shuffled.Slice((order[block] - '0') * BlockSize, BlockSize).CopyTo(plain[(Growth + block * BlockSize)..]);

        if (plain.Length >= PartySize)
        {
            data[BoxSize..PartySize].CopyTo(plain[BoxSize..]);
            if ((flags & PartyIsPlain) == 0)
                ApplyKey(plain[BoxSize..PartySize], personality);
        }
        return true;
    }

    /// <summary>Puts the boxed part back in the game's form, with a new checksum.</summary>
    private static void Encrypt(ReadOnlySpan<byte> plain, Span<byte> data)
    {
        Span<byte> shuffled = stackalloc byte[BlockSize * 4];
        string order = OrderFor(BinaryPrimitives.ReadUInt32LittleEndian(plain));
        for (int block = 0; block < 4; block++)
            plain.Slice(Growth + block * BlockSize, BlockSize).CopyTo(shuffled[((order[block] - '0') * BlockSize)..]);
        ushort checksum = 0;
        for (int i = 0; i < shuffled.Length; i += 2)
            checksum += BinaryPrimitives.ReadUInt16LittleEndian(shuffled[i..]);
        ApplyKey(shuffled, checksum);
        BinaryPrimitives.WriteUInt16LittleEndian(data[ChecksumOffset..], checksum);
        shuffled.CopyTo(data[Growth..]);
    }

    private static string OrderFor(uint personality) => BlockOrder[((personality >> 13) & 31) % 24];

    private static void ApplyKey(Span<byte> data, uint key)
    {
        for (int i = 0; i < data.Length; i += 2)
            BinaryPrimitives.WriteUInt16LittleEndian(data[i..], (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(data[i..]) ^ NextKey(ref key)));
    }

    private static ushort NextKey(ref uint key)
    {
        key = key * 0x41C64E6D + 0x6073;
        return (ushort)(key >> 16);
    }
}
