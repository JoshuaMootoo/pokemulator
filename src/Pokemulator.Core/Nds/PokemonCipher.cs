using System.Buffers.Binary;

namespace Pokemulator.Core.Nds;

/// <summary>
/// How every DS Pokemon game keeps a Pokemon: four shuffled blocks scrambled with their own checksum and, in the
/// party, more after them scrambled with the personality value. Only the length of that last part differs.
/// </summary>
internal static class PokemonCipher
{
    public const int BoxSize = 136;
    public const int LevelOffset = 0x8C, HpOffset = 0x8E;

    // The decrypted form keeps the same places, with the four blocks in their natural order.
    public const int Growth = 8, Moves = Growth + BlockSize, Names = Moves + BlockSize, Origins = Names + BlockSize;

    private const int BlockSize = 32;
    private const int MailOffset = 0x9C, MailSize = 56;
    private const int FlagsOffset = 4, ChecksumOffset = 6;
    private const int IvsOffset = Moves + 0x10;
    private const uint NicknamedFlag = 1u << 31;
    private const ushort PartyIsPlain = 1, BoxIsPlain = 2, IsBroken = 4;

    // For each ordering, the positions of the four blocks.
    private static readonly string[] BlockOrder =
    [
        "0123", "0132", "0213", "0312", "0231", "0321", "1023", "1032", "2013", "3012", "2031", "3021",
        "1203", "1302", "2103", "3102", "2301", "3201", "1230", "1320", "2130", "3120", "2310", "3210",
    ];

    /// <summary>
    /// Whether the level and HP could be real. That part has no checksum of its own, and for a moment after a change
    /// the game has it only partly scrambled.
    /// </summary>
    public static bool PartyMakesSense(ReadOnlySpan<byte> plain)
    {
        const int highestHp = 999;
        int hp = BinaryPrimitives.ReadUInt16LittleEndian(plain[HpOffset..]), maxHp = BinaryPrimitives.ReadUInt16LittleEndian(plain[(HpOffset + 2)..]);
        return plain[LevelOffset] is > 0 and <= 100 && maxHp is > 0 and <= highestHp && hp <= maxHp;
    }

    /// <summary>What to store in place of the HP so that the game reads it as zero, or null if it already does.</summary>
    public static ushort? FaintedHp(ReadOnlySpan<byte> data)
    {
        if (!PartyIsAtRest(data))
            return null; // It can wait a moment.
        uint key = BinaryPrimitives.ReadUInt32LittleEndian(data);
        ushort zero = 0;
        for (int i = BoxSize; i <= HpOffset; i += 2)
            zero = NextKey(ref key);
        return BinaryPrimitives.ReadUInt16LittleEndian(data[HpOffset..]) == zero ? null : zero;
    }

    /// <summary>What the games leave in a place without a Pokemon. It is scrambled too.</summary>
    public static byte[] Empty(int size)
    {
        var data = new byte[size];
        ApplyKey(data.AsSpan(Growth, BlockSize * 4), 0);
        ApplyKey(data.AsSpan(BoxSize), 0);
        return data;
    }

    /// <summary>Whether this is a place without a Pokemon.</summary>
    public static bool IsEmpty(ReadOnlySpan<byte> data)
    {
        Span<byte> plain = stackalloc byte[BoxSize];
        return TryDecrypt(data[..BoxSize], plain) && !plain.ContainsAnyExcept((byte)0);
    }

    /// <summary>
    /// Adds what the games work out when a Pokemon leaves the PC: its level and stats, with no status and no mail. The
    /// PC does not keep how hurt a Pokemon was.
    /// </summary>
    /// <param name="stats">Max HP, Attack, Defense, Speed, Special Attack and Special Defense.</param>
    /// <param name="hp">How much HP it has, or null for all of it.</param>
    /// <param name="gameVersion">The number of the running game, which a letter without anything on it has too.</param>
    public static byte[] ToParty(ReadOnlySpan<byte> boxed, int partySize, int level, ReadOnlySpan<int> stats, int? hp, byte gameVersion)
    {
        const byte english = 2;
        var party = new byte[partySize];
        boxed[..BoxSize].CopyTo(party);
        party[LevelOffset] = (byte)level;
        BinaryPrimitives.WriteUInt16LittleEndian(party.AsSpan(HpOffset), (ushort)Math.Min(hp ?? stats[0], stats[0]));
        for (int i = 0; i < stats.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(party.AsSpan(HpOffset + 2 + i * 2), (ushort)stats[i]);

        // No writer and no words. The games leave whatever was in memory in between.
        Span<byte> mail = party.AsSpan(MailOffset, MailSize);
        mail[5] = english;
        mail[6] = gameVersion;
        mail[7..].Fill(0xFF);
        foreach (int unused in (ReadOnlySpan<int>)[30, 34, 42, 50])
            mail.Slice(unused, 2).Clear();
        ApplyKey(party.AsSpan(BoxSize), BinaryPrimitives.ReadUInt32LittleEndian(party));
        return party;
    }

    /// <summary>Changes the nickname in place, or refuses if the game is part way through using this Pokemon.</summary>
    /// <param name="encodedName">Without the terminator.</param>
    /// <param name="room">How many bytes the game keeps for a name, with the terminator.</param>
    /// <param name="nicknamed">Whether it is a name of its own and not its species name.</param>
    public static bool TryRename(Span<byte> data, ReadOnlySpan<byte> encodedName, int room, bool nicknamed)
    {
        Span<byte> plain = stackalloc byte[BoxSize];
        if (encodedName.Length >= room || !IsAtRest(data) || !TryDecrypt(data[..BoxSize], plain))
            return false;
        Span<byte> name = plain.Slice(Names, room);
        name.Fill(0xFF);
        encodedName.CopyTo(name);
        uint ivs = BinaryPrimitives.ReadUInt32LittleEndian(plain[IvsOffset..]);
        BinaryPrimitives.WriteUInt32LittleEndian(plain[IvsOffset..], nicknamed ? ivs | NicknamedFlag : ivs & ~NicknamedFlag);
        Encrypt(plain, data);
        return true;
    }

    /// <summary>Whether all of the data is scrambled, so that the game is not using it this instant and it can be changed.</summary>
    public static bool IsAtRest(ReadOnlySpan<byte> data)
    {
        ushort checksum = BinaryPrimitives.ReadUInt16LittleEndian(data[ChecksumOffset..]);
        Span<byte> box = stackalloc byte[BlockSize * 4];
        data.Slice(Growth, box.Length).CopyTo(box);
        ApplyKey(box, checksum);
        return (BinaryPrimitives.ReadUInt16LittleEndian(data[FlagsOffset..]) & BoxIsPlain) == 0 && Sum(box) == checksum
            && (data.Length <= BoxSize || PartyIsAtRest(data));
    }

    private static bool PartyIsAtRest(ReadOnlySpan<byte> data)
    {
        Span<byte> plain = stackalloc byte[data.Length];
        data.CopyTo(plain);
        ApplyKey(plain[BoxSize..], BinaryPrimitives.ReadUInt32LittleEndian(data));
        // The status comes first, so it is what gives away that the game has only just begun.
        const uint highestStatus = 0xFFF;
        return (BinaryPrimitives.ReadUInt16LittleEndian(data[FlagsOffset..]) & PartyIsPlain) == 0
            && BinaryPrimitives.ReadUInt32LittleEndian(plain[BoxSize..]) <= highestStatus && PartyMakesSense(plain);
    }

    /// <summary>
    /// Returns false when the data does not add up because the game is still writing it. While walking around, the Gen 4
    /// games keep unscrambling the party where it lies, one Pokemon at a time. With a full party the same one can be
    /// open at the end of every frame, so this can read those too.
    /// </summary>
    /// <param name="plain">As long as the part of <paramref name="data"/> to decrypt.</param>
    public static bool TryDecrypt(ReadOnlySpan<byte> data, Span<byte> plain)
    {
        uint personality = BinaryPrimitives.ReadUInt32LittleEndian(data);
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(data[FlagsOffset..]);
        if ((flags & IsBroken) != 0)
            return false;

        data[..Growth].CopyTo(plain);
        Span<byte> shuffled = stackalloc byte[BlockSize * 4];
        data.Slice(Growth, shuffled.Length).CopyTo(shuffled);
        // While the game says it has it open, the checksum is only brought up to date at the end.
        if ((flags & BoxIsPlain) == 0 && !TryUnscramble(shuffled, BinaryPrimitives.ReadUInt16LittleEndian(data[ChecksumOffset..])))
            return false;

        string order = OrderFor(personality);
        for (int block = 0; block < 4; block++)
            shuffled.Slice((order[block] - '0') * BlockSize, BlockSize).CopyTo(plain[(Growth + block * BlockSize)..]);

        if (plain.Length > BoxSize)
        {
            data[BoxSize..plain.Length].CopyTo(plain[BoxSize..]);
            if ((flags & PartyIsPlain) == 0)
                ApplyKey(plain[BoxSize..], personality);
            if (!PartyMakesSense(plain) && PartyMakesSense(data))
                data[BoxSize..plain.Length].CopyTo(plain[BoxSize..]);
        }
        return true;
    }

    /// <summary>
    /// The game works from front to back, so part way through there is one place where scrambled and plain meet. The
    /// checksum tells where that is.
    /// </summary>
    private static bool TryUnscramble(Span<byte> data, ushort checksum)
    {
        Span<byte> asIs = stackalloc byte[data.Length], changed = stackalloc byte[data.Length];
        data.CopyTo(asIs);
        data.CopyTo(changed);
        ApplyKey(changed, checksum);
        return TryJoin(asIs, changed, data, checksum) || TryJoin(changed, asIs, data, checksum);
    }

    /// <summary>Finds how much of the front has to be followed by the rest of the back for the checksum to be right.</summary>
    private static bool TryJoin(ReadOnlySpan<byte> front, ReadOnlySpan<byte> back, Span<byte> joined, ushort checksum)
    {
        ushort sum = Sum(back);
        for (int length = 0; ; length += 2)
        {
            if (sum == checksum)
            {
                front[..length].CopyTo(joined);
                back[length..].CopyTo(joined[length..]);
                return true;
            }
            if (length == back.Length)
                return false;
            sum += (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(front[length..]) - BinaryPrimitives.ReadUInt16LittleEndian(back[length..]));
        }
    }

    private static ushort Sum(ReadOnlySpan<byte> data)
    {
        ushort sum = 0;
        for (int i = 0; i < data.Length; i += 2)
            sum += BinaryPrimitives.ReadUInt16LittleEndian(data[i..]);
        return sum;
    }

    /// <summary>Puts the boxed part back in the game's form, with a new checksum.</summary>
    private static void Encrypt(ReadOnlySpan<byte> plain, Span<byte> data)
    {
        Span<byte> shuffled = stackalloc byte[BlockSize * 4];
        string order = OrderFor(BinaryPrimitives.ReadUInt32LittleEndian(plain));
        for (int block = 0; block < 4; block++)
            plain.Slice(Growth + block * BlockSize, BlockSize).CopyTo(shuffled[((order[block] - '0') * BlockSize)..]);
        ushort checksum = Sum(shuffled);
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
