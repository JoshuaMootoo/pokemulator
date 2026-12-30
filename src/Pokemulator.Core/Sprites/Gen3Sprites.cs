using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Gen3;

namespace Pokemulator.Core.Sprites;

/// <summary>Pictures from the third generation, and hacks made from it.</summary>
internal sealed class Gen3Sprites : SpriteBook
{
    private const int EntrySize = 8, FrontSize = 64, IconSize = 32, IconPalettes = 6, PaletteSize = 32;
    private const int Unown = 201, LastSpecies = 412; // The rest of Unown's letters follow the last species.

    private readonly RomFile _rom;
    private readonly Places _at;

    private Gen3Sprites(RomFile rom, Places at) => (_rom, _at) = (rom, at);

    /// <summary>Where the tables are. The icon ones can be zero.</summary>
    private sealed record Places(uint Fronts, uint Palettes, uint ShinyPalettes, uint Icons, uint IconPaletteOf, uint IconPalettes);

    public static Gen3Sprites? TryOpen(RomFile rom)
    {
        if (GameLayout.For(rom) is not { } layout)
            return null;
        // Ruby and Sapphire have no list of where things are, unlike the others.
        Places? places = layout.Code.StartsWith("AX", StringComparison.Ordinal) ? Search(rom) : ReadList(rom);
        return places is null ? null : new Gen3Sprites(rom, places);
    }

    private static Places? ReadList(RomFile rom)
    {
        const uint list = 0x08000128;
        uint[] at = [.. Enumerable.Range(0, 7).Select(i => rom.ReadU32(list + (uint)i * 4))];
        return at.All(Tables.IsRom) ? new Places(at[0], at[2], at[3], at[4], at[5], at[6]) : null;
    }

    /// <summary>Finds the tables by the numbers their entries carry.</summary>
    private static Places? Search(RomFile rom)
    {
        const ushort frontSize = 0x800, firstShiny = 500, firstIconPalette = 56000;
        const int icons = 440, sample = 8;
        byte[] all = rom.ReadUpTo(RomFile.AdvanceStart, (int)rom.Length);
        uint? fronts = null, palettes = null, shiny = null, iconPalettes = null;
        for (int at = 0; at + EntrySize * sample <= all.Length; at += 4)
        {
            // Every entry is a pointer and two numbers.
            if (all[at + 3] != 0x08)
                continue;
            uint numbers = BinaryPrimitives.ReadUInt32LittleEndian(all.AsSpan(at + 4));
            if (numbers == frontSize && fronts is null && Counts(at, i => (uint)(frontSize | i << 16)))
                fronts = RomFile.AdvanceStart + (uint)at;
            else if (numbers == 0 && palettes is null && Counts(at, i => (uint)i))
                palettes = RomFile.AdvanceStart + (uint)at;
            else if (numbers == firstShiny && shiny is null && Counts(at, i => (uint)(firstShiny + i)))
                shiny = RomFile.AdvanceStart + (uint)at;
            else if (numbers == firstIconPalette && iconPalettes is null && Counts(at, i => (uint)(firstIconPalette + i), 3))
                iconPalettes = RomFile.AdvanceStart + (uint)at;
        }
        if (fronts is null || palettes is null)
            return null;
        // The icons come just before the palettes, with a list of who uses which in between.
        uint iconPaletteOf = iconPalettes is { } found ? found - icons : 0, iconTable = iconPaletteOf - icons * 4;
        bool hasIcons = iconPalettes is not null && Enumerable.Range(1, sample).All(i => Tables.IsRom(rom.ReadU32(iconTable + (uint)i * 4)));
        return new Places(fronts.Value, palettes.Value, shiny ?? palettes.Value, hasIcons ? iconTable : 0, iconPaletteOf, iconPalettes ?? 0);

        bool Counts(int at, Func<int, uint> expected, int count = sample)
        {
            for (int i = 0; i < count; i++)
            {
                if (all[at + i * EntrySize + 3] != 0x08 || BinaryPrimitives.ReadUInt32LittleEndian(all.AsSpan(at + i * EntrySize + 4)) != expected(i))
                    return false;
            }
            return true;
        }
    }

    private static uint IndexOf(SpriteKey key) => (uint)(key is { Species: Unown, Form: > 0 } ? LastSpecies + key.Form : key.Species);

    private protected override Picture ReadFront(SpriteKey key)
    {
        const int mostPacked = 0x1400, mostPackedPalette = 0x80;
        byte[] data = Unpacking.Lz(_rom.ReadUpTo(_rom.ReadU32(_at.Fronts + IndexOf(key) * EntrySize), mostPacked));
        uint palettes = key.IsShiny ? _at.ShinyPalettes : _at.Palettes;
        byte[] palette = Unpacking.Lz(_rom.ReadUpTo(_rom.ReadU32(palettes + (uint)key.Species * EntrySize), mostPackedPalette));
        return Tiles.Draw16(data, FrontSize, FrontSize, Tiles.Palette(palette));
    }

    private protected override Picture? ReadIcon(SpriteKey key)
    {
        if (_at.Icons == 0)
            return null;
        uint index = IndexOf(key), icon = _rom.ReadU32(_at.Icons + index * 4);
        int palette = _rom.ReadU8(_at.IconPaletteOf + index);
        if (!Tables.IsRom(icon) || palette >= IconPalettes)
            return null;
        byte[] colours = _rom.ReadUpTo(_rom.ReadU32(_at.IconPalettes + (uint)palette * EntrySize), PaletteSize);
        return Tiles.Draw16(_rom.ReadUpTo(icon, IconSize * IconSize / 2), IconSize, IconSize, Tiles.Palette(colours));
    }

    public override void Dispose()
    {
        _rom.Dispose();
        base.Dispose();
    }
}
