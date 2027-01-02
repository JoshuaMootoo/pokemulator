using System.Buffers.Binary;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen4;

/// <summary>A Pokemon decoded from the 136-byte (boxed) or 236-byte (party) format of the Gen 4 games.</summary>
public sealed record Gen4Pokemon : Pokemon
{
    public const int BoxSize = PokemonCipher.BoxSize;
    public const int PartySize = 236;
    internal const int SpeciesCount = 494;

    internal const int Growth = PokemonCipher.Growth, Moves = PokemonCipher.Moves, Names = PokemonCipher.Names, Origins = PokemonCipher.Origins;

    private const int IvsOffset = Moves + 0x10, FormOffset = Moves + 0x18;
    private const uint EggFlag = 1u << 30;
    private const int NicknameSize = (NicknameLength + 1) * 2;
    internal const int UsualShinyValues = 8;
    private const int Shedinja = 292, Unown = 201;

    public required uint Personality { get; init; }
    public required uint OriginalTrainerId { get; init; }

    /// <summary>How many of 65536 values the game it is in takes as shiny.</summary>
    internal int ShinyValues { get; init; } = UsualShinyValues;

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

    /// <summary>The form it is stored with.</summary>
    private int StoredForm { get; init; }

    protected override int Form => Species == Unown ? StoredForm : 0;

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
        if (!PokemonCipher.TryDecrypt(data, plain))
            return false;
        int species = BinaryPrimitives.ReadUInt16LittleEndian(plain[Growth..]);
        bool inParty = plain.Length >= PartySize;
        if (species is 0 or >= SpeciesCount || (inParty && !PokemonCipher.PartyMakesSense(plain)))
            return false;
        pokemon = new Gen4Pokemon
        {
            Personality = BinaryPrimitives.ReadUInt32LittleEndian(plain),
            OriginalTrainerId = BinaryPrimitives.ReadUInt32LittleEndian(plain[(Growth + 4)..]),
            Species = species,
            StoredForm = plain[FormOffset] >> 3,
            Nickname = Gen4Text.Decode(plain.Slice(Names, NicknameSize)),
            IsEgg = (BinaryPrimitives.ReadUInt32LittleEndian(plain[IvsOffset..]) & EggFlag) != 0,
            Level = inParty ? plain[PokemonCipher.LevelOffset] : 0,
            Experience = BinaryPrimitives.ReadInt32LittleEndian(plain[(PokemonCipher.Growth + 8)..]),
            Condition = inParty ? Conditions.FromFlags(plain[PokemonCipher.BoxSize]) : Condition.None,
            Hp = inParty ? BinaryPrimitives.ReadUInt16LittleEndian(plain[PokemonCipher.HpOffset..]) : 0,
            MaxHp = inParty ? BinaryPrimitives.ReadUInt16LittleEndian(plain[(PokemonCipher.HpOffset + 2)..]) : 0,
        };
        return true;
    }

    /// <inheritdoc cref="PokemonCipher.TryRename"/>
    internal static bool TryRename(Span<byte> data, ReadOnlySpan<byte> encodedName, bool nicknamed) =>
        PokemonCipher.TryRename(data, encodedName, NicknameSize, nicknamed);
}
