using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Nds;

/// <summary>The party in the save of a DS game, for moving Pokemon between it and the PC.</summary>
/// <param name="address">Where that part of the save starts.</param>
/// <param name="pokemonSize">How long a Pokemon is in the party. In the PC it always is <see cref="PokemonCipher.BoxSize"/>.</param>
/// <param name="extraSize">How much more some games keep for each place in the party, after all the Pokemon.</param>
internal readonly struct DsParty(IGameMemory memory, uint address, int pokemonSize, int extraSize = 0)
{
    public const int Slots = 6;
    private const uint CountOffset = 4, Start = 8;

    private const int ItemOffset = PokemonCipher.Growth + 2, FirstMail = 137, LastMail = 148;

    private uint AddressOf(int slot) => address + Start + (uint)(slot * pokemonSize);

    private uint ExtraOf(int slot) => AddressOf(Slots) + (uint)(slot * extraSize);

    /// <summary>Swaps two places, or returns false while the game is using either Pokemon.</summary>
    public bool TrySwap(uint first, uint second)
    {
        byte[] firstData = ReadBytes(first, pokemonSize), secondData = ReadBytes(second, pokemonSize);
        if (!PokemonCipher.IsAtRest(firstData) || !PokemonCipher.IsAtRest(secondData))
            return false;
        memory.Write(first, secondData);
        memory.Write(second, firstData);

        uint firstExtra = ExtraOf(SlotAt(first)), secondExtra = ExtraOf(SlotAt(second));
        byte[] extra = ReadBytes(firstExtra, extraSize);
        memory.Write(firstExtra, ReadBytes(secondExtra, extraSize));
        memory.Write(secondExtra, extra);
        return true;
    }

    /// <summary>Moves Pokemon between the party and the PC the way the game's own PC does.</summary>
    /// <param name="from">Where the Pokemon to deposit is, or null to only withdraw.</param>
    /// <param name="boxPlace">Where the Pokemon to withdraw is, or a free place to deposit in.</param>
    /// <param name="joining">What the Pokemon to withdraw is in the party, or null to only deposit.</param>
    public BoxMoveResult Move(uint? from, uint boxPlace, byte[]? joining)
    {
        int count = (int)memory.ReadU32(address + CountOffset);
        if (from is null && count >= Slots)
            return BoxMoveResult.PartyFull;

        var party = new List<byte[]>(Slots);
        for (int slot = 0; slot < count; slot++)
        {
            byte[] member = ReadBytes(AddressOf(slot), pokemonSize);
            if (!PokemonCipher.IsAtRest(member))
                return BoxMoveResult.Busy;
            party.Add(member);
        }

        int place = from is { } leavingFrom ? SlotAt(leavingFrom) : count;
        byte[] leaving = PokemonCipher.Empty(PokemonCipher.BoxSize);
        if (from is not null)
        {
            leaving = party[place][..PokemonCipher.BoxSize];
            if (HoldsMail(leaving))
                return BoxMoveResult.HoldsMail;
        }

        memory.Write(boxPlace, leaving);
        if (joining is not null)
        {
            memory.Write(AddressOf(place), joining);
            memory.Write(ExtraOf(place), new byte[extraSize]);
            memory.Write(address + CountOffset, BitConverter.GetBytes(Math.Max(count, place + 1)));
            return BoxMoveResult.Done;
        }

        for (int slot = place; slot < count - 1; slot++)
        {
            memory.Write(AddressOf(slot), party[slot + 1]);
            memory.Write(ExtraOf(slot), ReadBytes(ExtraOf(slot + 1), extraSize));
        }
        memory.Write(AddressOf(count - 1), PokemonCipher.Empty(pokemonSize));
        memory.Write(ExtraOf(count - 1), new byte[extraSize]);
        memory.Write(address + CountOffset, BitConverter.GetBytes(count - 1));
        return BoxMoveResult.Done;
    }

    private int SlotAt(uint pokemon) => (int)(pokemon - AddressOf(0)) / pokemonSize;

    private byte[] ReadBytes(uint from, int length)
    {
        var data = new byte[length];
        memory.Read(from, data);
        return data;
    }

    /// <summary>The letter itself is kept with the party, so the PC does not take a Pokemon holding one.</summary>
    private static bool HoldsMail(ReadOnlySpan<byte> data)
    {
        Span<byte> plain = stackalloc byte[PokemonCipher.BoxSize];
        return PokemonCipher.TryDecrypt(data, plain) && BinaryPrimitives.ReadUInt16LittleEndian(plain[ItemOffset..]) is >= FirstMail and <= LastMail;
    }
}
