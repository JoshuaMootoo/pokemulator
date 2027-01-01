using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Pokemulator.Core.Games;
using Pokemulator.Core.Gen3;

namespace Pokemulator.Tests;

/// <summary>Builds a ROM that lays its data out like one of the games, Emerald by default, and plays back a script. See tests/fake-rom.</summary>
internal sealed class FakeRom
{
    public const int Bulbasaur = 1, Ivysaur = 2, Pikachu = 25, Zigzagoon = 288, Linoone = 289, Mudkip = 283,
        Marshtomp = 284, Poochyena = 286, Wurmple = 290, Silcoon = 291, Cascoon = 293, Shedinja = 303;

    public const int Littleroot = 0x00, Route101 = 0x10, Route102 = 0x11, Route103 = 0x12, Petalburg = 0x07, BattleFrontier = 0x3A;

    private const uint RomBase = 0x08000000;
    private readonly GameLayout _layout;
    private readonly uint _save1 = 0x02025A00, _save2 = 0x02024A54, _storage = 0x02029808;

    private readonly byte[] _rom = new byte[0x900000];
    private readonly MemoryStream _script = new();
    private uint _freeText = RomBase + 0x700000;
    private int _partyCount;
    private uint[]? _spriteTables;
    private int _spriteCount;

    public FakeRom(bool lowerCaseNames = false, GameLayout? layout = null)
    {
        _layout = layout ?? GameLayouts.All.Single(l => l.Family == GameFamily.Emerald);
        if (!_layout.Family.SaveMoves)
            (_save1, _save2, _storage) = (_layout.SaveBlock1, _layout.SaveBlock2, _layout.PokemonStorage);

        // Branch over the header, and the list of tables after it, to the player program.
        const int program = 0x200;
        Put32(RomBase, 0xEA000000 | (program - 8) / 4);
        "POKEMON EMER"u8.CopyTo(_rom.AsSpan(0xA0));
        System.Text.Encoding.ASCII.GetBytes(_layout.Code + "01").CopyTo(_rom, 0xAC);
        _rom[0xBC] = _layout.Revisions[^1];
        _rom[0xB2] = 0x96;
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "player.bin")).CopyTo(_rom, program);

        foreach ((int species, string name) in new[]
        {
            (Bulbasaur, "BULBASAUR"), (Ivysaur, "IVYSAUR"), (Pikachu, "PIKACHU"), (Zigzagoon, "ZIGZAGOON"),
            (Linoone, "LINOONE"), (Mudkip, "MUDKIP"), (Marshtomp, "MARSHTOMP"), (Poochyena, "POOCHYENA"),
            (Wurmple, "WURMPLE"), (Silcoon, "SILCOON"), (Cascoon, "CASCOON"), (Shedinja, "SHEDINJA"),
        })
        {
            string shown = lowerCaseNames ? name[0] + name[1..].ToLowerInvariant() : name;
            Encode(shown, 11).CopyTo(_rom, (int)(_layout.SpeciesNames - RomBase) + species * 11);
        }

        foreach ((int area, string name) in new[]
        {
            (Littleroot, "LITTLEROOT TOWN"), (Route101, "ROUTE 101"), (Route102, "ROUTE 102"),
            (Route103, "ROUTE 103"), (BattleFrontier, "BATTLE FRONTIER"),
        })
        {
            SetAreaName(area, name);
        }

        SetEvolution(Zigzagoon, 0, Linoone);
        SetEvolution(Mudkip, 0, Marshtomp);
        SetEvolution(Wurmple, 0, Silcoon);
        SetEvolution(Wurmple, 1, Cascoon);
    }

    public void SetAreaName(int area, string name)
    {
        GameFamily family = _layout.Family;
        if (area < family.FirstArea || area >= family.EndOfAreas)
            return;
        uint text = Allocate(24);
        Encode(name, 24).CopyTo(_rom, (int)(text - RomBase));
        Put32(_layout.AreaNames + (uint)((area - family.FirstArea) * family.AreaEntrySize) + family.AreaNamePointer, text);
    }

    public void SetEvolution(int from, int slot, int to)
    {
        uint entry = _layout.EvolutionTable + (uint)(from * 40 + slot * 8);
        Put32(entry, 4 | 20 << 16); // Level up at 20
        Put32(entry + 4, (uint)to);
    }

    public void SetTypes(int species, byte first, byte second) =>
        SetCode(_layout.SpeciesInfo + (uint)species * 28 + 6, first, second);

    public void SetTypeName(int type, string name) => SetCode(_layout.TypeNames + (uint)type * 7, Encode(name, 7));

    /// <summary>Puts wild Pokemon on a map. Each slot is a species and its lowest and highest level.</summary>
    public void SetWalkingEncounters(int index, int map, int area, params (int Species, byte Low, byte High)[] slots)
    {
        uint header = Allocate(0x1C), maps = 0x08700000 - 0x1000, info = Allocate(8), table = Allocate(slots.Length * 4);
        Put32(_layout.MapGroups, maps);
        Put32(maps + (uint)map * 4, header);
        _rom[header - RomBase + 0x14] = (byte)area;
        for (int i = 0; i < slots.Length; i++)
            Put32(table + (uint)i * 4, slots[i].Low | (uint)slots[i].High << 8 | (uint)slots[i].Species << 16);
        Put32(info + 4, table);
        uint entry = _layout.WildEncounters + (uint)index * 20;
        Put32(entry, (uint)map << 8);
        Put32(entry + 4, info);
        Put32(entry + 20, 0xFFFF);
    }

    /// <summary>Gives a boss a team with these levels.</summary>
    public void SetBoss(int trainer, string name, params byte[] levels)
    {
        uint party = Allocate(levels.Length * 8), entry = _layout.Trainers + (uint)trainer * 40;
        Encode(name, 12).CopyTo(_rom, (int)(entry - RomBase) + 4);
        for (int i = 0; i < levels.Length; i++)
            _rom[party - RomBase + i * 8 + 2] = levels[i];
        Put32(entry + 32, (uint)levels.Length);
        Put32(entry + 36, party);
    }

    public void SetCode(uint address, params byte[] code) => code.CopyTo(_rom, (int)(address - RomBase));

    public void SetStarter(int choice, int species) =>
        SetSpecies(_layout.Gifts[choice].Species, species);

    public void SetSpecies(uint address, int species) =>
        BinaryPrimitives.WriteUInt16LittleEndian(_rom.AsSpan((int)(address - RomBase)), (ushort)species);

    public void SetCode(uint address, params ushort[] code) => SetCode(address, code.SelectMany(BitConverter.GetBytes).ToArray());

    private uint Allocate(int size)
    {
        uint address = _freeText;
        _freeText += (uint)(size + 3) & ~3u;
        return address;
    }

    /// <summary>Gives a Pokemon pictures: one 64 by 64 for battles and one 32 by 32 for the party screen.</summary>
    /// <param name="front">Which of the 16 colours each pixel has. Zero is see-through.</param>
    public void SetSprite(int species, byte[] front, byte[] icon, ushort[] palette, ushort[] shinyPalette)
    {
        if (_spriteTables is null)
        {
            const int species440 = 440;
            _spriteTables = [.. new[] { 8, 8, 8, 8, 4, 1, 8 }.Select(size => Allocate(species440 * size))];
            foreach ((int at, uint table) in new[] { 0x128, 0x12C, 0x130, 0x134, 0x138, 0x13C, 0x140 }.Zip(_spriteTables))
                Put32(RomBase + (uint)at, table);
        }
        uint[] tables = _spriteTables;
        Put32(tables[0] + (uint)species * 8, Add(Pack(Tile(front, 64))));
        Put32(tables[2] + (uint)species * 8, Add(Pack(MemoryMarshal.AsBytes<ushort>(palette))));
        Put32(tables[3] + (uint)species * 8, Add(Pack(MemoryMarshal.AsBytes<ushort>(shinyPalette))));
        Put32(tables[4] + (uint)species * 4, Add(Tile(icon, 32)));
        // The games share six palettes among all the icons, so here a seventh Pokemon would change the first one's colours.
        int shared = _spriteCount++ % 6;
        SetHeaderByte((int)(tables[5] - RomBase) + species, (byte)shared);
        Put32(tables[6] + (uint)shared * 8, Add(MemoryMarshal.AsBytes<ushort>(palette).ToArray()));

        uint Add(byte[] data)
        {
            uint address = Allocate(data.Length);
            data.CopyTo(_rom, address - RomBase);
            return address;
        }

        // In squares of 8 by 8, with two pixels to a byte.
        static byte[] Tile(byte[] pixels, int width)
        {
            var data = new byte[pixels.Length / 2];
            for (int i = 0; i < pixels.Length; i++)
            {
                int x = i % width, y = i / width, to = (y / 8 * (width / 8) + x / 8) * 64 + y % 8 * 8 + x % 8;
                data[to / 2] |= (byte)(pixels[i] << to % 2 * 4);
            }
            return data;
        }

        // In the form of the console's compression, without making anything smaller.
        static byte[] Pack(ReadOnlySpan<byte> data)
        {
            var packed = new List<byte> { 0x10, (byte)data.Length, (byte)(data.Length >> 8), 0 };
            for (int i = 0; i < data.Length; i++)
            {
                if (i % 8 == 0)
                    packed.Add(0);
                packed.Add(data[i]);
            }
            return [.. packed];
        }
    }

    public void SetHeaderByte(int offset, byte value) => _rom[offset] = value;

    /// <summary>Schedules a memory write. Calls must be in frame order.</summary>
    public FakeRom At(uint frame, uint address, params ReadOnlySpan<byte> data)
    {
        Span<byte> header = stackalloc byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(header, frame);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], address);
        BinaryPrimitives.WriteUInt32LittleEndian(header[8..], (uint)data.Length);
        _script.Write(header);
        _script.Write(data);
        _script.Write(new byte[(4 - data.Length % 4) % 4]);
        return this;
    }

    public FakeRom LoadSave(uint frame, uint trainerId, string name) => this
        .At(frame, _save2, Encode(name, 8))
        .At(frame, _save2 + 0x0A, Bytes(trainerId))
        .PointTo(frame, _layout.SaveBlock1, _save1)
        .PointTo(frame, _layout.SaveBlock2, _save2)
        .PointTo(frame, _layout.PokemonStorage, _storage);

    private FakeRom PointTo(uint frame, uint pointer, uint target) =>
        _layout.Family.SaveMoves ? At(frame, pointer, Bytes(target)) : this;

    public FakeRom Walk(uint frame, int area) => this
        .At(frame, _layout.MapHeader + 0x14, (byte)area)
        .At(frame, _layout.Main + _layout.Family.InBattle, 0)
        .At(frame, _layout.Main + 4, Bytes(_layout.Overworld | 1));

    public FakeRom GivePokeBalls(uint frame) => At(frame, _save1 + _layout.Family.PokeBallsPocket, Bytes(4 | 5 << 16));

    public FakeRom SetBadges(uint frame, int count)
    {
        int first = _layout.Family.FirstBadgeFlag, flags = ((1 << count) - 1) << (first % 8);
        return At(frame, _save1 + _layout.Family.Flags + (uint)first / 8, (byte)flags, (byte)(flags >> 8));
    }

    public FakeRom SetParty(uint frame, int slot, byte[] pokemon)
    {
        _partyCount = Math.Max(_partyCount, slot + 1);
        if (_layout.PartyCount != 0)
            At(frame, _layout.PartyCount, (byte)_partyCount);
        return At(frame, _layout.PlayerParty + (uint)slot * 100, pokemon);
    }

    public FakeRom SetHp(uint frame, int slot, int hp) =>
        At(frame, _layout.PlayerParty + (uint)slot * 100 + 86, (byte)hp, (byte)(hp >> 8));

    public FakeRom SetBox(uint frame, int slot, byte[] pokemon) =>
        At(frame, _storage + 4 + (uint)slot * 80, pokemon.AsSpan(0, 80));

    public FakeRom StartBattle(uint frame, BattleTypes types, byte[] enemy) => StartBattle(frame, (uint)types, enemy);

    /// <param name="flags">As the game itself has them.</param>
    public FakeRom StartBattle(uint frame, uint flags, byte[] enemy) => this
        .At(frame, _layout.EnemyParty, enemy)
        .At(frame, _layout.BattleTypeFlags, Bytes(flags | 4)) // The game always sets the "is master" bit too.
        .At(frame, _layout.Main + 4, Bytes(0x08038421))
        .At(frame, _layout.Main + _layout.Family.InBattle, 2);

    /// <summary>Swaps the first Pokemon for one on loan, keeping the player's own in the save, as the catching lesson in Petalburg City does.</summary>
    public FakeRom StartLesson(uint frame, byte[] own, byte[] lent) => this
        .At(frame, _save1 + _layout.Family.CatchingLessonStep!.Value, 2, 0)
        .At(frame, _save1 + 0x238, own)
        .SetParty(frame, 0, lent);

    public FakeRom EndLesson(uint frame, byte[] own) => this
        .SetParty(frame, 0, own)
        .At(frame, _save1 + _layout.Family.CatchingLessonStep!.Value, 3, 0);

    public FakeRom EndBattle(uint frame, BattleOutcome outcome) => this
        .At(frame, _layout.BattleOutcome, (byte)outcome)
        .At(frame, _layout.Main + _layout.Family.InBattle, 0)
        .At(frame, _layout.Main + 4, Bytes(_layout.Overworld | 1));

    public string Save(string directory, string name = "fake.gba")
    {
        var rom = (byte[])_rom.Clone();
        byte[] script = _script.ToArray();
        script.CopyTo(rom, 0x800000);
        rom.AsSpan(0x800000 + script.Length, 4).Fill(0xFF);
        string path = Path.Combine(directory, name);
        File.WriteAllBytes(path, rom);
        return path;
    }

    private void Put32(uint address, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(_rom.AsSpan((int)(address - RomBase)), value);

    private static byte[] Bytes(uint value) => BitConverter.GetBytes(value);

    public static byte[] Encode(string text, int length)
    {
        var bytes = new byte[length];
        bytes.AsSpan().Fill(0xFF);
        for (int i = 0; i < text.Length; i++)
        {
            bytes[i] = text[i] switch
            {
                ' ' => 0,
                >= '0' and <= '9' => (byte)(0xA1 + text[i] - '0'),
                >= 'A' and <= 'Z' => (byte)(0xBB + text[i] - 'A'),
                >= 'a' and <= 'z' => (byte)(0xD5 + text[i] - 'a'),
                _ => throw new ArgumentException($"No encoding for '{text[i]}'"),
            };
        }
        return bytes;
    }
}
