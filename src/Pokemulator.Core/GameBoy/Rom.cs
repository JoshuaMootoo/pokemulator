using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.GameBoy;

/// <summary>Helpers for the way Game Boy cartridges are laid out, in banks of 16 KB.</summary>
internal static class Rom
{
    private const int BankSize = 0x4000;
    private const uint SwitchableBank = 0x4000;

    /// <summary>The address, with its bank, of a place in the ROM file.</summary>
    public static uint At(int fileOffset) =>
        fileOffset < BankSize ? (uint)fileOffset : (uint)(fileOffset / BankSize) << 16 | SwitchableBank + (uint)(fileOffset % BankSize);

    /// <summary>Follows a two-byte pointer to somewhere in the same bank.</summary>
    public static uint ReadPointer(this IGameMemory memory, uint address) => (address & 0xFFFF0000) | memory.ReadU16(address);

    /// <summary>Follows a pointer with its bank in front.</summary>
    public static uint ReadFarPointer(this IGameMemory memory, uint address) =>
        (uint)memory.ReadU8(address) << 16 | memory.ReadU16(address + 1);

    /// <summary>The address just after the next byte with a value. Gives up after a while, in case a hacked ROM never has one.</summary>
    public static uint SkipPast(this IGameMemory memory, uint address, byte value)
    {
        const int farthest = 64;
        for (int i = 0; i < farthest && memory.ReadU8(address) != value; i++)
            address++;
        return address + 1;
    }

    public static string ReadText(this IGameMemory memory, uint address, int length)
    {
        Span<byte> text = stackalloc byte[length];
        memory.Read(address, text);
        return GameBoyText.Decode(text);
    }

    public static string ReadName(this IGameMemory memory, uint address, int length)
    {
        string name = memory.ReadText(address, length);
        // Some names are capitals apart from a character that holds a whole "'s" or "Poké".
        bool isCapitals = name.Length > 1 && char.IsAsciiLetterUpper(name[0]) && name.Count(char.IsAsciiLetterLower) <= name.Count(char.IsAsciiLetterUpper);
        return GameText.ToTitleCase(isCapitals ? name.ToUpperInvariant() : name);
    }

    /// <summary>Reads names stored one after another, each ending when the next begins.</summary>
    public static string[] ReadNames(this IGameMemory memory, uint address, int count)
    {
        const int longest = 20;
        var names = new string[count];
        for (int i = 0; i < count; i++)
        {
            names[i] = memory.ReadName(address, longest);
            for (int length = 0; length < longest && memory.ReadU8(address) != GameBoyText.Terminator; length++)
                address++;
            address++;
        }
        return names;
    }
}
