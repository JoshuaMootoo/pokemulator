using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Gen4;
using Pokemulator.Core.Nds;

namespace Pokemulator.Tests;

public class Gen4Tests
{
    private static readonly string[] Layouts =
    [
        "ABCD", "ABDC", "ACBD", "ACDB", "ADBC", "ADCB", "BACD", "BADC", "BCAD", "BCDA", "BDAC", "BDCA",
        "CABD", "CADB", "CBAD", "CBDA", "CDAB", "CDBA", "DABC", "DACB", "DBAC", "DBCA", "DCAB", "DCBA",
    ];

    /// <summary>Writes a Pokemon in the game's encrypted form, separately from the decoder it tests.</summary>
    private static byte[] Make(uint personality, int species, string nickname, int level, int hp, int item = 0, int form = 0)
    {
        var data = new byte[236];
        BinaryPrimitives.WriteUInt32LittleEndian(data, personality);
        var blocks = new Dictionary<char, byte[]> { ['A'] = new byte[32], ['B'] = new byte[32], ['C'] = new byte[32], ['D'] = new byte[32] };
        BinaryPrimitives.WriteUInt16LittleEndian(blocks['A'], (ushort)species);
        BinaryPrimitives.WriteUInt16LittleEndian(blocks['A'].AsSpan(2), (ushort)item);
        BinaryPrimitives.WriteUInt32LittleEndian(blocks['A'].AsSpan(4), 77);
        blocks['B'][0x18] = (byte)(form << 3);
        blocks['C'].AsSpan(0, 22).Fill(0xFF);
        Gen4Text.Encode(nickname).CopyTo(blocks['C'], 0);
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
    public void Reads_renames_and_faints_a_pokemon_in_every_block_order()
    {
        for (uint order = 0; order < 32; order++)
        {
            byte[] data = Make(order << 13 | 5, 387, "TURTWIG", 12, 33);
            Assert.True(Gen4Pokemon.TryDecode(data, out Gen4Pokemon? pokemon));
            Assert.Equal((387, "TURTWIG", 12, 33, 40), (pokemon!.Species, pokemon.Nickname, pokemon.Level, pokemon.Hp, pokemon.MaxHp));

            Assert.True(Gen4Pokemon.TryRename(data, Gen4Text.Encode("Moss é"), nicknamed: true));
            Assert.True(Gen4Pokemon.TryDecode(data, out Gen4Pokemon? renamed));
            Assert.Equal(("Moss é", pokemon.Key, 33), (renamed!.Nickname, renamed.Key, renamed.Hp));

            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x8E), PokemonCipher.FaintedHp(data)!.Value);
            Assert.True(Gen4Pokemon.TryDecode(data, out Gen4Pokemon? fainted));
            Assert.Equal((0, 40, 12), (fainted!.Hp, fainted.MaxHp, fainted.Level));
            Assert.Null(PokemonCipher.FaintedHp(data));
        }
    }

    [Fact]
    public void A_half_written_pokemon_is_not_read()
    {
        byte[] data = Make(9, 387, "TURTWIG", 12, 33);
        data[40] ^= 1;
        Assert.False(Gen4Pokemon.TryDecode(data, out _));
        Assert.False(Gen4Pokemon.TryDecode(new byte[236], out _));

        // The level and HP have no checksum, so only numbers that cannot be real give them away.
        byte[] scrambled = Make(9, 387, "TURTWIG", 12, 33);
        scrambled[0x8F] ^= 0xFF;
        Assert.False(Gen4Pokemon.TryDecode(scrambled, out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reads_a_pokemon_wherever_the_game_is_in_it_but_does_not_move_it(bool unscrambling)
    {
        byte[] atRest = Make(9 << 13 | 5, 387, "TURTWIG", 12, 33), plain = Make(9 << 13 | 5, 387, "TURTWIG", 12, 33);
        Scramble(plain.AsSpan(8, 128), BinaryPrimitives.ReadUInt16LittleEndian(plain.AsSpan(6)));
        Scramble(plain.AsSpan(136), 9 << 13 | 5);
        Assert.True(PokemonCipher.IsAtRest(atRest));
        Assert.False(PokemonCipher.IsAtRest(plain));

        (byte[] done, byte[] rest) = unscrambling ? (plain, atRest) : (atRest, plain);
        for (int place = 10; place < 136; place += 2)
        {
            byte[] box = [.. done[..place], .. rest[place..136], .. atRest[136..]];
            AssertReads(box);
            Assert.True(!PokemonCipher.IsAtRest(box) || box.AsSpan().SequenceEqual(atRest));
        }
        if (!unscrambling)
            return;
        for (int place = 138; place < 236; place += 2)
            Assert.False(PokemonCipher.IsAtRest([.. atRest[..136], .. plain[136..place], .. atRest[place..]]));
        AssertReads([.. atRest[..136], .. plain[136..]]);

        static void AssertReads(byte[] data)
        {
            Assert.True(Gen4Pokemon.TryDecode(data, out Gen4Pokemon? pokemon));
            Assert.Equal((387, "TURTWIG", 12, 33, 40), (pokemon!.Species, pokemon.Nickname, pokemon.Level, pokemon.Hp, pokemon.MaxHp));
        }
    }

    [Fact]
    public void Reads_which_letter_an_unown_is()
    {
        const int unown = 201, shellos = 422;
        Assert.Equal(27, FormOf(unown));
        Assert.Equal(0, FormOf(shellos)); // Other forms have no pictures yet.

        static int FormOf(int species)
        {
            Assert.True(Gen4Pokemon.TryDecode(Make(5, species, "FORM", 12, 33, form: 27), out Gen4Pokemon? pokemon));
            return pokemon!.Sprite.Form;
        }
    }

    [Fact]
    public void Expands_the_games_compression()
    {
        // Read from the end: a flag byte, three plain bytes, then a copy of 12 bytes from 3 further on.
        byte[] packed = [1, 2, /* copy */ 0x00, 0x90, 30, 20, 10, 0b0001_0000, 0, 0, 0, 0, 0, 0, 0, 0];
        BinaryPrimitives.WriteUInt32LittleEndian(packed.AsSpan(8), 8u << 24 | 14);
        BinaryPrimitives.WriteInt32LittleEndian(packed.AsSpan(12), 1);
        byte[] result = BackwardsCompression.Expand(packed);
        Assert.Equal(17, result.Length);
        Assert.Equal([1, 2], result[..2]);
        Assert.Equal([30, 20, 10], result[^3..]);
        Assert.Equal([20, 10, 30, 20, 10], result[^8..^3]);
    }

    [Fact]
    public void Finds_script_commands_whatever_comes_before_them()
    {
        byte[] script = [7, 0x96, 0, 133, 0, 20, 0, 0, 0, 0x0C, 0x80, 0x97, 0, 175, 0, 9, 0, 0x24, 1, 0xE7, 1, 25, 0, 0, 0];
        Assert.Equal([(133, 20)], Find(script, SpecialKind.Gift));
        Assert.Equal([(175, 0)], Find(script, SpecialKind.Egg));
        Assert.Equal([(487, 25)], Find(script, SpecialKind.OneOff));
    }

    [Fact]
    public void Finds_the_one_a_script_chooses()
    {
        // The variables hold message numbers first, then the two choices, then the battle.
        byte[] script = [0x28, 0, 5, 0x80, 3, 0, 0x28, 0, 5, 0x80, 0xE3, 1, 0x28, 0, 6, 0x80, 0xE4, 1, 0xBD, 2, 4, 0x80, 47, 0, 0, 0];
        Assert.Equal([(483, 47)], Find(script, SpecialKind.OneOff, 0x8005, -1));
        Assert.Equal([(484, 47)], Find(script, SpecialKind.OneOff, 0x8006, -1));
    }

    [Fact]
    public void Finds_what_a_johto_script_offers()
    {
        // Species in one variable and level in another, with a level for each game.
        byte[] battle = [41, 0, 0x0A, 0x40, 250, 0, 41, 0, 4, 0x80, 45, 0, 41, 0, 4, 0x80, 70, 0, 0x4D, 2, 0x0A, 0x40, 4, 0x80, 0, 0, 0, 0];
        Assert.Equal([(250, 45)], Find(battle, SpecialKind.OneOff, 0x400A, 0, ScriptCommands.Johto));
        Assert.Equal([(250, 70)], Find(battle, SpecialKind.OneOff, 0x400A, 1, ScriptCommands.Johto));

        // An item handed over first, and how many, are not Pokemon.
        byte[] item = [41, 0, 4, 0x80, 0xAB, 1, 41, 0, 5, 0x80, 1, 0];
        Assert.Equal([(250, 45)], Find([.. item, .. battle], SpecialKind.OneOff, 0x400A, 0, ScriptCommands.Johto));

        byte[] prizes = [43, 0, 2, 0x40, 63, 0, 43, 0, 2, 0x40, 23, 0, 137, 0, 2, 0x40, 15, 0, 0, 0, 0, 0];
        Assert.Equal([(63, 15), (23, 15)], Find(prizes, SpecialKind.Gift, 0x4002, null, ScriptCommands.Johto));
    }

    [Fact]
    public void Tells_apart_several_in_one_script()
    {
        byte[] script = [0xBD, 2, 144, 0, 60, 0, 0x1F, 0, 0xBD, 2, 4, 0x80, 12, 0, 0x1F, 0, 0xBD, 2, 146, 0, 61, 0, 0x1F, 0];
        Assert.Equal([(144, 60)], Gen4Encounters.FindInScript(script, ScriptCommands.Sinnoh, new ScriptedPokemon(1, SpecialKind.OneOff)));
        Assert.Equal([(146, 61)], Gen4Encounters.FindInScript(script, ScriptCommands.Sinnoh, new ScriptedPokemon(1, SpecialKind.OneOff, Skip: 1)));
        Assert.Empty(Gen4Encounters.FindInScript(script, ScriptCommands.Sinnoh, new ScriptedPokemon(1, SpecialKind.OneOff, Skip: 2)));
    }

    [Fact]
    public void Finds_what_a_honey_tree_picks_from()
    {
        // A legendary on the same map, an item handed over, the battle, then a draw from four and a species for each number.
        byte[] script =
        [
            0xBD, 2, 243, 0, 60, 0, 0x1F, 0, 0x28, 0, 4, 0x80, 94, 0, 0xBD, 2, 4, 0x80, 23, 0, 0x1F, 0, 0xB7, 1, 0x0C, 0x80, 4, 0,
            0x28, 0, 4, 0x80, 190, 0, 0x28, 0, 4, 0x80, 190, 0, 0x28, 0, 4, 0x80, 0x1F, 1, 0x28, 0, 4, 0x80, 0xBE, 1, 0x28, 0, 4, 0x80, 17, 0,
        ];
        Assert.Equal([190, 190, 287, 446], Gen4Encounters.FindTree(script, ScriptCommands.Sinnoh).Select(s => s.Species));
        Assert.All(Gen4Encounters.FindTree(script, ScriptCommands.Sinnoh), s => Assert.Equal((23, 23, 25), (s.MinLevel, s.MaxLevel, s.Chance)));

        byte[] onlyOne = [0xBD, 2, 15, 0, 15, 0, 0x1F, 0];
        Assert.Equal([new WildSlot(15, 15, 15, 100)], Gen4Encounters.FindTree(onlyOne, ScriptCommands.Sinnoh));
    }

    [Fact]
    public void Shiny_depends_on_how_many_values_the_game_takes()
    {
        Assert.True(Gen4Pokemon.TryDecode(Make(77 ^ 100, 387, "TURTWIG", 12, 33), out Gen4Pokemon? pokemon));
        Assert.False(pokemon!.IsShiny);
        Assert.True((pokemon with { ShinyValues = 128 }).IsShiny);
        Assert.False((pokemon with { ShinyValues = 100 }).IsShiny);
    }

    private static List<(int, int)> Find(byte[] script, SpecialKind kind, int? variable = null, int? choice = 0, ScriptCommands? commands = null) =>
        Gen4Encounters.FindInScript(script, commands ?? ScriptCommands.Sinnoh, new ScriptedPokemon(1, kind, null, variable, choice));

    /// <summary>
    /// Reads a real copy, for checking addresses. Set POKEMULATOR_DS_GAME to its path.
    /// POKEMULATOR_REPORT names a file for what was read.
    /// </summary>
    [SkippableFact]
    public void Reads_a_real_copy()
    {
        string? path = Environment.GetEnvironmentVariable("POKEMULATOR_DS_GAME");
        Skip.If(path is null, "No DS game to check.");
        using var rom = new NdsRom(File.OpenRead(path!));
        Gen4Reader? reader = Gen4Reader.TryCreate(new NoMemory(), rom);
        Skip.If(reader is null, "Not a Gen 4 game.");
        var enforcer = new Gen4Enforcer(new NoMemory(), reader!, rom);
        Assert.Empty(enforcer.Unavailable);

        GameData data = reader!.Data;
        Assert.Equal("Bulbasaur", data.SpeciesName(1));
        Assert.Equal("Arceus", data.SpeciesName(493));
        Assert.InRange(data.Bosses.Count, 10, 19);
        Assert.All(data.Bosses, b => Assert.InRange(b.TopLevel, 5, 99));
        Assert.True(data.Encounters.Count > 60);

        RealCopyReport.Write(data);
    }

    private const uint PartyAt = 0x100, BoxAt = 0x1000, ExtraAt = PartyAt + 8 + 6 * 236;

    private static (FakeMemory Memory, DsParty Party, byte[][] Members) MakeParty(params int[] items)
    {
        var memory = new FakeMemory();
        byte[][] members = [.. items.Select((item, i) => Make((uint)(i << 13 | 5), 387 + i, "ONE", 12, 33, item))];
        memory.Write(PartyAt, [6, 0, 0, 0, (byte)items.Length, 0, 0, 0]);
        for (int i = 0; i < 6; i++)
        {
            memory.Write(PartyAt + 8 + (uint)i * 236, i < members.Length ? members[i] : PokemonCipher.Empty(236));
            memory.Write(ExtraAt + (uint)i * 5, i < members.Length ? [.. Enumerable.Repeat((byte)(i + 1), 5)] : new byte[5]);
        }
        memory.Write(BoxAt, PokemonCipher.Empty(136));
        return (memory, new DsParty(memory, PartyAt, 236, 5), members);
    }

    [Fact]
    public void Depositing_closes_the_gap_and_withdrawing_adds_to_the_end()
    {
        (FakeMemory memory, DsParty party, byte[][] members) = MakeParty(0, 0, 0);
        Assert.True(PokemonCipher.IsEmpty(memory.Take(BoxAt, 136)));

        Assert.Equal(BoxMoveResult.Done, party.Move(PartyAt + 8, BoxAt, null));
        Assert.Equal(2u, memory.ReadU32(PartyAt + 4));
        Assert.Equal([.. members[1], .. members[2], .. PokemonCipher.Empty(236)], memory.Take(PartyAt + 8, 3 * 236));
        Assert.Equal([2, 2, 2, 2, 2, 3, 3, 3, 3, 3, 0, 0, 0, 0, 0], memory.Take(ExtraAt, 15));
        Assert.Equal(members[0][..136], memory.Take(BoxAt, 136));

        byte[] joining = PokemonCipher.ToParty(memory.Take(BoxAt, 136), 236, 12, [40, 11, 12, 13, 14, 15], 7, 12);
        Assert.Equal(BoxMoveResult.Done, party.Move(null, BoxAt, joining));
        Assert.Equal(3u, memory.ReadU32(PartyAt + 4));
        Assert.True(PokemonCipher.IsEmpty(memory.Take(BoxAt, 136)));
        Assert.True(PokemonCipher.IsAtRest(memory.Take(PartyAt + 8 + 2 * 236, 236)));
        Assert.True(Gen4Pokemon.TryDecode(memory.Take(PartyAt + 8 + 2 * 236, 236), out Gen4Pokemon? back));
        Assert.Equal((387, 12, 7, 40), (back!.Species, back.Level, back.Hp, back.MaxHp));
    }

    [Fact]
    public void Swapping_with_the_PC_takes_the_same_place()
    {
        (FakeMemory memory, DsParty party, byte[][] members) = MakeParty(0, 0, 0, 0, 0, 0);
        byte[] joining = Make(9 << 13 | 5, 399, "NEW", 5, 20);
        memory.Write(BoxAt, joining[..136]);

        Assert.Equal(BoxMoveResult.PartyFull, party.Move(null, BoxAt, joining));
        Assert.Equal(BoxMoveResult.Done, party.Move(PartyAt + 8 + 236, BoxAt, joining));
        Assert.Equal(6u, memory.ReadU32(PartyAt + 4));
        Assert.Equal([.. members[0], .. joining, .. members[2]], memory.Take(PartyAt + 8, 3 * 236));
        Assert.Equal(members[1][..136], memory.Take(BoxAt, 136));
        Assert.Equal([1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 3, 3, 3, 3, 3], memory.Take(ExtraAt, 15));
    }

    [Fact]
    public void The_PC_takes_no_mail_and_nobody_the_game_is_using()
    {
        (FakeMemory memory, DsParty party, _) = MakeParty(137, 148, 149);
        byte[] before = memory.Take(0, 0x2000);
        Assert.Equal(BoxMoveResult.HoldsMail, party.Move(PartyAt + 8, BoxAt, null));
        Assert.Equal(BoxMoveResult.HoldsMail, party.Move(PartyAt + 8 + 236, BoxAt, null));
        Assert.Equal(before, memory.Take(0, 0x2000));
        Assert.Equal(BoxMoveResult.Done, party.Move(PartyAt + 8 + 2 * 236, BoxAt, null));

        (memory, party, byte[][] members) = MakeParty(0, 0);
        Scramble(members[1].AsSpan(8, 128), BinaryPrimitives.ReadUInt16LittleEndian(members[1].AsSpan(6)));
        memory.Write(PartyAt + 8 + 236, members[1]);
        before = memory.Take(0, 0x2000);
        Assert.Equal(BoxMoveResult.Busy, party.Move(PartyAt + 8, BoxAt, null));
        Assert.Equal(before, memory.Take(0, 0x2000));
    }

    private sealed class FakeMemory : IGameMemory
    {
        private readonly byte[] _bytes = new byte[0x2000];

        public void Read(uint address, Span<byte> destination) => _bytes.AsSpan((int)address, destination.Length).CopyTo(destination);
        public void Write(uint address, ReadOnlySpan<byte> data) => data.CopyTo(_bytes.AsSpan((int)address));
        public byte[] Take(uint address, int length) => _bytes[(int)address..((int)address + length)];
    }

    private sealed class NoMemory : IGameMemory
    {
        public void Read(uint address, Span<byte> destination) => destination.Clear();
        public void Write(uint address, ReadOnlySpan<byte> data) { }
    }
}
