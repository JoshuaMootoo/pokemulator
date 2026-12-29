using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Gen5;
using Pokemulator.Core.Nds;

namespace Pokemulator.Tests;

public class Gen5Tests
{
    private static readonly string[] Layouts =
    [
        "ABCD", "ABDC", "ACBD", "ACDB", "ADBC", "ADCB", "BACD", "BADC", "BCAD", "BCDA", "BDAC", "BDCA",
        "CABD", "CADB", "CBAD", "CBDA", "CDAB", "CDBA", "DABC", "DACB", "DBAC", "DBCA", "DCAB", "DCBA",
    ];

    /// <summary>Writes a Pokemon in the game's encrypted form, separately from the decoder it tests.</summary>
    private static byte[] Make(uint personality, int species, string nickname, int level, int hp)
    {
        var data = new byte[220];
        BinaryPrimitives.WriteUInt32LittleEndian(data, personality);
        var blocks = new Dictionary<char, byte[]> { ['A'] = new byte[32], ['B'] = new byte[32], ['C'] = new byte[32], ['D'] = new byte[32] };
        BinaryPrimitives.WriteUInt16LittleEndian(blocks['A'], (ushort)species);
        BinaryPrimitives.WriteUInt32LittleEndian(blocks['A'].AsSpan(4), 77);
        blocks['C'].AsSpan(0, 22).Fill(0xFF);
        Gen5Text.Encode(nickname).CopyTo(blocks['C'], 0);
        byte[] shuffled = [.. Layouts[(personality >> 13 & 31) % 24].SelectMany(c => blocks[c])];
        ushort sum = 0;
        for (int i = 0; i < 128; i += 2)
            sum += BinaryPrimitives.ReadUInt16LittleEndian(shuffled.AsSpan(i));
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(6), sum);
        Scramble(shuffled, sum);
        shuffled.CopyTo(data, 8);
        data[0x8C] = (byte)level;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x8E), (ushort)hp);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x90), 40);
        Scramble(data.AsSpan(136), personality);
        return data;
    }

    private static void Scramble(Span<byte> data, uint seed)
    {
        for (int i = 0; i < data.Length; i += 2)
        {
            seed = seed * 0x41C64E6D + 0x6073;
            data[i] ^= (byte)(seed >> 16);
            data[i + 1] ^= (byte)(seed >> 24);
        }
    }

    [Fact]
    public void Reads_and_renames_a_pokemon_in_every_block_order()
    {
        for (uint order = 0; order < 32; order++)
        {
            byte[] data = Make(order << 13 | 5, 495, "Snivy", 12, 33);
            Assert.True(Gen5Pokemon.TryDecode(data, out Gen5Pokemon? pokemon));
            Assert.Equal((495, "Snivy", 12, 33, 40), (pokemon!.Species, pokemon.Nickname, pokemon.Level, pokemon.Hp, pokemon.MaxHp));

            Assert.True(Gen5Pokemon.TryRename(data, Gen5Text.Encode("Moss é♂"), nicknamed: true));
            Assert.True(Gen5Pokemon.TryDecode(data, out Gen5Pokemon? renamed));
            Assert.Equal(("Moss é♂", pokemon.Key, 33), (renamed!.Nickname, renamed.Key, renamed.Hp));
        }
    }

    [Fact]
    public void Reads_a_text_file()
    {
        string[] lines = Gen5Text.ReadLines(TextFile([.. "Snivy".Select(c => (ushort)c)], [], [0xF000, 0x0100, 1, 7, 'O', 'k', 0xFFFE, 0x246D],
            [0xF100, .. Pack("Tepig")]));
        Assert.Equal(["Snivy", "", "Ok ♂", "Tepig"], lines);
    }

    /// <summary>Nine bits a character, ending with all nine set.</summary>
    private static List<ushort> Pack(string text)
    {
        var packed = new List<ushort>();
        int held = 0, bits = 0;
        foreach (int code in text.Select(c => (int)c).Append(0x1FF))
        {
            held |= code << bits;
            for (bits += 9; bits >= 16; bits -= 16, held >>= 16)
                packed.Add((ushort)held);
        }
        packed.Add((ushort)held);
        return packed;
    }

    private static byte[] TextFile(params ushort[][] lines)
    {
        const int section = 16;
        int at = 4 + lines.Length * 8;
        var file = new byte[section + at + lines.Sum(l => (l.Length + 1) * 2)];
        BinaryPrimitives.WriteUInt16LittleEndian(file, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(2), (ushort)lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(12), section);
        ushort key = 0x7C89;
        for (int i = 0; i < lines.Length; i++, key += 0x2983)
        {
            ushort[] codes = [.. lines[i], 0xFFFF];
            BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(section + 4 + i * 8), at);
            BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(section + 8 + i * 8), (ushort)codes.Length);
            ushort now = key;
            foreach (ushort code in codes)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(section + at), (ushort)(code ^ now));
                now = (ushort)(now << 3 | now >> 13);
                at += 2;
            }
        }
        return file;
    }

    [Fact]
    public void Says_which_season_a_pokemon_needs()
    {
        var record = new byte[232 * 4];
        for (int season = 0; season < 4; season++)
        {
            Span<byte> table = record.AsSpan(season * 232);
            table[0] = 20;
            for (int slot = 0; slot < 12; slot++)
            {
                int species = slot == 0 && season == 3 ? 613 : 504 | 1 << 11; // One in another form.
                BinaryPrimitives.WriteUInt16LittleEndian(table[(8 + slot * 4)..], (ushort)species);
                table[8 + slot * 4 + 2] = 4;
                table[8 + slot * 4 + 3] = 6;
            }
        }
        var areas = new EncounterBuilder(650);
        Gen5Encounters.AddMap(areas, 7, record);
        AreaEncounters area = Assert.Single(areas.Build());
        Assert.Equal(
            [new WildPokemon(EncounterMethod.Walking, 504, 4, 6, 100), new WildPokemon(EncounterMethod.Walking, 613, 4, 6, 20, "Only in winter")],
            area.Wild);
    }

    [Fact]
    public void Lists_what_a_hidden_grotto_can_have()
    {
        var grotto = new byte[78];
        int[] species = [183, 183, 183, 214, 507, 507, 507, 507, 206, 206, 206, 206];
        for (int i = 0; i < species.Length; i++)
        {
            Span<byte> group = grotto.AsSpan(i / 4 * 26);
            BinaryPrimitives.WriteUInt16LittleEndian(group[(i % 4 * 2)..], (ushort)species[i]);
            group[8 + i % 4] = 15;
            group[12 + i % 4] = 10;
        }
        var areas = new EncounterBuilder(650);
        Gen5Encounters.AddGrotto(areas, 7, grotto);
        Assert.Equal([(206, 10, 15, 75), (507, 10, 15, 20), (183, 10, 15, 3), (214, 10, 15, 1)],
            Assert.Single(areas.Build()).Wild.Select(w => (w.Species, w.MinLevel, w.MaxLevel, w.Chance)));
    }

    [Fact]
    public void Finds_code_wherever_its_calls_go()
    {
        var pattern = new CodePattern(0x2800, CodePattern.Call, CodePattern.CallEnd, CodePattern.Branch(3));
        ushort[] code = [0x2800, 0x2800, 0xF123, 0xFEDC, 0xD37F, 0x2800, 0xF123, 0xFEDC, 0xD27F];
        Assert.Equal(1, pattern.FindIn(code));
        Assert.Equal(-1, pattern.FindIn(code, 2));
    }

    [Fact]
    public void Finds_code_only_when_it_is_there_once()
    {
        var pattern = new CodePattern(0x2800, CodePattern.Branch(1));
        Assert.Equal(1, pattern.FindOnce([0x2100, 0x2800, 0xD105]));
        Assert.Null(pattern.FindOnce([0x2800, 0xD105, 0x2800, 0xD106]));
        Assert.Null(pattern.FindOnce([0x2800, 0xD005]));
    }

    [Fact]
    public void Changes_code_only_while_it_is_loaded_and_puts_it_back()
    {
        const int start = 0x100;
        var memory = new Memory();
        var pattern = new CodePattern(0x2800, CodePattern.Branch(1), 0x2001);
        LoadedCode code = pattern.Load(memory, start, [0x2100, 0x2800, 0xD105, 0x2001], 1)!;

        code.Set(true, (_, was) => CodePattern.Always(was));
        Assert.Equal(0, memory.ReadU16(start + 4));

        memory.Write(start + 2, [0x00, 0x28, 0x05, 0xD1, 0x01, 0x20]);
        code.Set(true, (_, was) => CodePattern.Always(was));
        Assert.Equal(0xE005, memory.ReadU16(start + 4));
        code.Set(false, (_, was) => CodePattern.Always(was));
        Assert.Equal(0xD105, memory.ReadU16(start + 4));
    }

    [Theory]
    [InlineData(false, ItemKinds.All, BattlePockets.All)]
    [InlineData(true, ItemKinds.All, BattlePockets.PokeBalls)]
    [InlineData(true, ItemKinds.Healing, BattlePockets.PokeBalls | BattlePockets.Boosters)]
    [InlineData(true, ItemKinds.Boosters, BattlePockets.PokeBalls | BattlePockets.Healing)]
    internal void Poke_balls_always_stay_in_the_battle_bag(bool block, ItemKinds kinds, BattlePockets allowed) =>
        Assert.Equal(allowed, new Restrictions { BlockBattleItems = block, BlockedItems = kinds }.AllowedPockets());

    /// <summary>Reads a real copy, for checking addresses. Uses the same settings as the Gen 4 one.</summary>
    [SkippableFact]
    public void Reads_a_real_copy()
    {
        string? path = Environment.GetEnvironmentVariable("POKEMULATOR_DS_GAME");
        Skip.If(path is null, "No DS game to check.");
        using var rom = new NdsRom(File.OpenRead(path!));
        Gen5Reader? reader = Gen5Reader.TryCreate(new NoMemory(), rom);
        Skip.If(reader is null, "Not a Gen 5 game.");
        var enforcer = new Gen5Enforcer(new NoMemory(), reader!, rom);
        GameData data = reader!.Data;
        RealCopyReport.Write(data);

        Assert.Empty(enforcer.Unavailable);
        Assert.Equal("Bulbasaur", data.SpeciesName(1));
        Assert.Equal("Genesect", data.SpeciesName(649));
        Assert.All(data.BossesByDifficulty, bosses => Assert.Equal(9, bosses.Count));
        Assert.All(data.BossesByDifficulty.SelectMany(b => b), b => Assert.InRange(b.TopLevel, 5, 99));
        Assert.True(data.Encounters.Count > 40);
    }

    private sealed class Memory : IGameMemory
    {
        private readonly byte[] _bytes = new byte[0x200];

        public void Read(uint address, Span<byte> destination) => _bytes.AsSpan((int)address, destination.Length).CopyTo(destination);
        public void Write(uint address, ReadOnlySpan<byte> data) => data.CopyTo(_bytes.AsSpan((int)address));
    }

    private sealed class NoMemory : IGameMemory
    {
        public void Read(uint address, Span<byte> destination) => destination.Clear();
        public void Write(uint address, ReadOnlySpan<byte> data) { }
    }
}
