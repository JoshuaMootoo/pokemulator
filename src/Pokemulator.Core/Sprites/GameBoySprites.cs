using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.GameBoy;
using Pokemulator.Core.GameBoy.Gen1;
using Pokemulator.Core.GameBoy.Gen2;

namespace Pokemulator.Core.Sprites;

/// <summary>Pictures from the first two generations.</summary>
internal static class GameBoySprites
{
    // More than any picture takes, packed.
    public const int MostPacked = 0x800;

    public static SpriteBook? TryOpen(RomFile rom) =>
        Gen1Layout.For(rom) is { } gen1 ? new Gen1Sprites(rom, gen1) : Gen2Layout.For(rom) is { } gen2 ? new Gen2Sprites(rom, gen2) : null;
}

internal sealed class Gen1Sprites(RomFile rom, Gen1Layout layout) : SpriteBook
{
    private const int StatsSize = 28, PicturePointer = 11, Mew = 151, PaletteSize = 8;

    private protected override Picture ReadFront(SpriteKey key)
    {
        int number = rom.ReadU8(layout.PokedexOrder + (uint)key.Species - 1);
        if (number == 0)
            throw new InvalidDataException("That is one of the gaps in the list.");
        bool isApart = number == Mew && layout.MewBaseStats != 0;
        uint stats = isApart ? layout.MewBaseStats : layout.BaseStats + (uint)((number - 1) * StatsSize);
        ushort pointer = rom.ReadU16(stats + PicturePointer);

        // The game works the bank out from the order the Pokemon were added in. Two are at the end of the bank before.
        uint bank = isApart ? 0x01u : key.Species switch
        {
            < 0x1F => 0x09,
            < 0x4A => 0x0A,
            < 0x74 => 0x0B,
            0x74 when pointer > 0x7000 => 0x0B,
            < 0x99 => 0x0C,
            0x99 when pointer > 0x7000 => 0x0C,
            _ => 0x0D,
        };
        (byte[] data, int width, int height) = Gen1Unpacking.Unpack(rom.ReadUpTo(bank << 16 | pointer, GameBoySprites.MostPacked));
        int[] palette = Tiles.Palette(rom.ReadUpTo(layout.Palettes + (uint)(rom.ReadU8(layout.PaletteOfSpecies + (uint)number) * PaletteSize), PaletteSize),
            firstIsClear: false);
        return Tiles.Draw4(data, width, height, palette).WithoutBackground(palette[0]);
    }

    public override void Dispose()
    {
        rom.Dispose();
        base.Dispose();
    }
}

internal sealed class Gen2Sprites(RomFile rom, Gen2Layout layout) : SpriteBook
{
    private const int StatsSize = 32, PictureSize = 17, PointerSize = 6, PaletteSize = 8, Unown = 201;

    private protected override Picture ReadFront(SpriteKey key)
    {
        int size = rom.ReadU8(layout.BaseStats + (uint)((key.Species - 1) * StatsSize) + PictureSize), width = size & 15, height = size >> 4;
        uint pointer = key.Species == Unown ? layout.UnownPictures + (uint)(key.Form * PointerSize) : layout.Pictures + (uint)((key.Species - 1) * PointerSize);
        uint bank = layout.PictureBank(rom.ReadU8(pointer));
        byte[] data = Unpacking.Gen2(rom.ReadUpTo(bank << 16 | rom.ReadU16(pointer + 1), GameBoySprites.MostPacked));

        // Only the middle two colours are kept, first the usual ones and then the shiny ones.
        byte[] colours = rom.ReadUpTo(layout.Palettes + (uint)(key.Species * PaletteSize) + (key.IsShiny ? 4u : 0), 4);
        int[] palette =
        [
            unchecked((int)0xFFFFFFFF),
            Tiles.Colour(BinaryPrimitives.ReadUInt16LittleEndian(colours)),
            Tiles.Colour(BinaryPrimitives.ReadUInt16LittleEndian(colours.AsSpan(2))),
            unchecked((int)0xFF000000),
        ];
        return Tiles.Draw4(data, width, height, palette).WithoutBackground(palette[0]);
    }

    public override void Dispose()
    {
        rom.Dispose();
        base.Dispose();
    }
}
