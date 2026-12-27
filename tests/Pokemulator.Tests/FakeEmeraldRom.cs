using System.Buffers.Binary;
using Pokemulator.Core.Emerald;

namespace Pokemulator.Tests;

/// <summary>Builds a ROM that lays its data out like Emerald and plays back a script. See tests/fake-rom.</summary>
internal sealed class FakeEmeraldRom
{
    public const int Bulbasaur = 1, Ivysaur = 2, Pikachu = 25, Zigzagoon = 288, Linoone = 289, Mudkip = 283,
        Marshtomp = 284, Poochyena = 286, Wurmple = 290, Silcoon = 291, Cascoon = 293, Shedinja = 303;

    public const int Littleroot = 0x00, Route101 = 0x10, Route102 = 0x11, Route103 = 0x12, BattleFrontier = 0x3A;

    private const uint RomBase = 0x08000000;
    private const uint Save1 = 0x02025A00, Save2 = 0x02024A54, Storage = 0x02029808;

    private readonly byte[] _rom = new byte[0x900000];
    private readonly MemoryStream _script = new();
    private uint _freeText = RomBase + 0x700000;

    public FakeEmeraldRom(bool lowerCaseNames = false)
    {
        // Branch over the header to the player program.
        Put32(RomBase, 0xEA00002E);
        "POKEMON EMER"u8.CopyTo(_rom.AsSpan(0xA0));
        "BPEE01"u8.CopyTo(_rom.AsSpan(0xAC));
        _rom[0xB2] = 0x96;
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "player.bin")).CopyTo(_rom, 0xC0);

        foreach ((int species, string name) in new[]
        {
            (Bulbasaur, "BULBASAUR"), (Ivysaur, "IVYSAUR"), (Pikachu, "PIKACHU"), (Zigzagoon, "ZIGZAGOON"),
            (Linoone, "LINOONE"), (Mudkip, "MUDKIP"), (Marshtomp, "MARSHTOMP"), (Poochyena, "POOCHYENA"),
            (Wurmple, "WURMPLE"), (Silcoon, "SILCOON"), (Cascoon, "CASCOON"), (Shedinja, "SHEDINJA"),
        })
        {
            string shown = lowerCaseNames ? name[0] + name[1..].ToLowerInvariant() : name;
            Encode(shown, 11).CopyTo(_rom, (int)(0x083185C8 - RomBase) + species * 11);
        }

        foreach ((int area, string name) in new[]
        {
            (Littleroot, "LITTLEROOT TOWN"), (Route101, "ROUTE 101"), (Route102, "ROUTE 102"),
            (Route103, "ROUTE 103"), (BattleFrontier, "BATTLE FRONTIER"),
        })
        {
            Encode(name, 24).CopyTo(_rom, (int)(_freeText - RomBase));
            Put32(0x085A147C + (uint)area * 8 + 4, _freeText);
            _freeText += 24;
        }

        SetEvolution(Zigzagoon, 0, Linoone);
        SetEvolution(Mudkip, 0, Marshtomp);
        SetEvolution(Wurmple, 0, Silcoon);
        SetEvolution(Wurmple, 1, Cascoon);
    }

    public void SetEvolution(int from, int slot, int to)
    {
        uint entry = 0x0832531C + (uint)(from * 40 + slot * 8);
        Put32(entry, 4 | 20 << 16); // Level up at 20
        Put32(entry + 4, (uint)to);
    }

    /// <summary>Puts wild Pokemon on a map. Each slot is a species and its lowest and highest level.</summary>
    public void SetWalkingEncounters(int index, int map, int area, params (int Species, byte Low, byte High)[] slots)
    {
        uint header = Allocate(0x1C), maps = 0x08700000 - 0x1000, info = Allocate(8), table = Allocate(slots.Length * 4);
        Put32(0x08486578, maps);
        Put32(maps + (uint)map * 4, header);
        _rom[header - RomBase + 0x14] = (byte)area;
        for (int i = 0; i < slots.Length; i++)
            Put32(table + (uint)i * 4, slots[i].Low | (uint)slots[i].High << 8 | (uint)slots[i].Species << 16);
        Put32(info + 4, table);
        uint entry = 0x08552D48 + (uint)index * 20;
        Put32(entry, (uint)map << 8);
        Put32(entry + 4, info);
        Put32(entry + 20, 0xFFFF);
    }

    /// <summary>Gives a boss a team with these levels.</summary>
    public void SetBoss(int trainer, string name, params byte[] levels)
    {
        uint party = Allocate(levels.Length * 8), entry = 0x08310030 + (uint)trainer * 40;
        Encode(name, 12).CopyTo(_rom, (int)(entry - RomBase) + 4);
        for (int i = 0; i < levels.Length; i++)
            _rom[party - RomBase + i * 8 + 2] = levels[i];
        Put32(entry + 32, (uint)levels.Length);
        Put32(entry + 36, party);
    }

    public void SetCode(uint address, params byte[] code) => code.CopyTo(_rom, (int)(address - RomBase));

    public void SetStarter(int choice, int species) =>
        BinaryPrimitives.WriteUInt16LittleEndian(_rom.AsSpan((int)(0x085B1DF8 - RomBase) + choice * 2), (ushort)species);

    private uint Allocate(int size)
    {
        uint address = _freeText;
        _freeText += (uint)(size + 3) & ~3u;
        return address;
    }

    public void SetHeaderByte(int offset, byte value) => _rom[offset] = value;

    /// <summary>Schedules a memory write. Calls must be in frame order.</summary>
    public FakeEmeraldRom At(uint frame, uint address, params ReadOnlySpan<byte> data)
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

    public FakeEmeraldRom LoadSave(uint frame, uint trainerId, string name) => this
        .At(frame, Save2, Encode(name, 8))
        .At(frame, Save2 + 0x0A, Bytes(trainerId))
        .At(frame, 0x03005D8C, Bytes(Save1))
        .At(frame, 0x03005D90, Bytes(Save2))
        .At(frame, 0x03005D94, Bytes(Storage));

    public FakeEmeraldRom Walk(uint frame, int area) => this
        .At(frame, 0x02037318 + 0x14, (byte)area)
        .At(frame, 0x030022C0 + 0x439, 0)
        .At(frame, 0x030022C4, Bytes(0x08085E5D));

    public FakeEmeraldRom GivePokeBalls(uint frame) => At(frame, Save1 + 0x650, Bytes(4 | 5 << 16));

    public FakeEmeraldRom SetBadges(uint frame, int count)
    {
        int flags = ((1 << count) - 1) << 7;
        return At(frame, Save1 + 0x1270 + 0x10C, (byte)flags, (byte)(flags >> 8));
    }

    public FakeEmeraldRom SetParty(uint frame, int slot, byte[] pokemon) =>
        At(frame, 0x020244EC + (uint)slot * 100, pokemon);

    public FakeEmeraldRom SetHp(uint frame, int slot, int hp) =>
        At(frame, 0x020244EC + (uint)slot * 100 + 86, (byte)hp, (byte)(hp >> 8));

    public FakeEmeraldRom SetBox(uint frame, int slot, byte[] pokemon) =>
        At(frame, Storage + 4 + (uint)slot * 80, pokemon.AsSpan(0, 80));

    public FakeEmeraldRom StartBattle(uint frame, BattleTypes types, byte[] enemy) => this
        .At(frame, 0x02024744, enemy)
        .At(frame, 0x02022FEC, Bytes((uint)types | 4)) // The game always sets the "is master" bit too.
        .At(frame, 0x030022C4, Bytes(0x08038421))
        .At(frame, 0x030022C0 + 0x439, 2);

    public FakeEmeraldRom EndBattle(uint frame, BattleOutcome outcome) => this
        .At(frame, 0x0202433A, (byte)outcome)
        .At(frame, 0x030022C0 + 0x439, 0)
        .At(frame, 0x030022C4, Bytes(0x08085E5D));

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
