using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.GameBoy;
using Pokemulator.Core.GameBoy.Gen1;
using Pokemulator.Core.GameBoy.Gen2;

namespace Pokemulator.Tests;

/// <summary>The Game Boy and Game Boy Color games, on stand-ins that hold only what each test needs.</summary>
public class GameBoyTests
{
    private const int Rattata = 0xA5, Raticate = 0xA6; // First generation numbers
    private const int Sentret = 161, Furret = 162;

    [Theory]
    [InlineData("Zippy")]
    [InlineData("Mr. X-2?")]
    [InlineData("♂ and ♀")]
    public void Text_survives_a_round_trip(string text)
    {
        Assert.True(GameBoyText.CanEncode(text));
        Assert.Equal(text, GameBoyText.Decode(GameBoyText.Encode(text)));
    }

    [Fact]
    public void Text_stops_at_the_end_and_knows_what_it_cannot_write()
    {
        Assert.Equal("RED", GameBoyText.Decode([0x91, 0x84, 0x83, 0x50, 0x80]));
        Assert.False(GameBoyText.CanEncode("Zoë"));
    }

    [Fact]
    public void Works_out_stats_and_experience_as_the_games_do()
    {
        const ushort dvs = 0xD931; // Attack 13, Defense 9, Speed 3, Special 1
        Assert.Equal([15, 13, 9, 3, 1], Enumerable.Range(0, 5).Select(stat => Formulas.Dv(dvs, stat)));
        Assert.Equal(20, Formulas.Stat(isHp: true, baseStat: 39, dv: 15, statExperience: 0, level: 5));
        Assert.Equal(11, Formulas.Stat(isHp: false, baseStat: 52, dv: 13, statExperience: 0, level: 5));
        byte[] mediumSlow = [0x65, 0x8F, 100, 140];
        Assert.Equal((135, 179, 1059860), (Formulas.Experience(mediumSlow, 5), Formulas.Experience(mediumSlow, 6), Formulas.Experience(mediumSlow, 100)));
    }

    [Fact]
    public void Reads_how_far_a_pokemon_is_towards_its_next_level()
    {
        byte[] mediumSlow = [0x65, 0x8F, 100, 140];
        (FakeGameBoy red, Gen1Layout first) = Gen1Game("Pokemon Red");
        red.SetParty(first.Party, PokemonShape.Gen1, ("Biter", Rattata, 5, 9, 16));
        red.Write(first.Party.PokemonAt(0) + (uint)PokemonShape.Gen1.Experience, [0, 0, 157]);
        Gen1Reader old = Gen1Reader.TryCreate(red)!;
        red.Write(new Gen1Tables(red, first).BaseStatsOf(Rattata) + 19, [3]);
        red.Write(first.GrowthRates + 3 * 4, mediumSlow);
        Pokemon biter = old.Read()!.Party[0];
        Assert.Equal((157, (135, 179)), (biter.Experience, old.ExperienceAround(biter.Species, biter.Level)));

        (FakeGameBoy crystal, Gen2Layout second) = Gen2Game("Pokemon Crystal");
        crystal.SetParty(second.Party, PokemonShape.Gen2, ("Scout", Sentret, 5, 9, 16));
        crystal.Write(second.Party.PokemonAt(0) + (uint)PokemonShape.Gen2.Experience, [0, 0, 157]);
        Gen2Reader reader = Gen2Reader.TryCreate(crystal)!;
        crystal.Write(second.BaseStats + (Sentret - 1) * 32 + 22, [3]);
        crystal.Write(second.GrowthRates + 3 * 4, mediumSlow);
        Pokemon scout = reader.Read()!.Party[0];
        Assert.Equal((157, (135, 179)), (scout.Experience, reader.ExperienceAround(scout.Species, scout.Level)));
    }

    [Theory]
    [InlineData("Pokemon Red")]
    [InlineData("Pokemon Blue")]
    [InlineData("Pokemon Yellow")]
    public void Reads_a_first_generation_game(string title)
    {
        (FakeGameBoy game, Gen1Layout layout) = Gen1Game(title);
        game.SetParty(layout.Party, PokemonShape.Gen1, ("Biter", Rattata, 4, 9, 16));
        game.Write(layout.Badges, [0b00000011]);

        (IGameReader reader, _) = SupportedGames.Recognise(game)!.Value;
        GameSnapshot now = reader.Read()!;

        Assert.Equal(title, reader.Data.Title);
        Assert.Equal(("RED", 0x1A2B4u, 2, 2), (now.PlayerName, now.TrainerId, now.Badges, now.NextBoss));
        Pokemon pokemon = Assert.Single(now.Party);
        Assert.Equal(("Biter", Rattata, 4, 9, 16), (pokemon.Nickname, pokemon.Species, pokemon.Level, pokemon.Hp, pokemon.MaxHp));
        Assert.True(now.PlayerIsFree);
    }

    [Theory]
    [InlineData("Pokemon Gold")]
    [InlineData("Pokemon Silver")]
    [InlineData("Pokemon Crystal")]
    public void Reads_a_second_generation_game(string title)
    {
        (FakeGameBoy game, Gen2Layout layout) = Gen2Game(title);
        game.SetParty(layout.Party, PokemonShape.Gen2, ("Scout", Sentret, 4, 9, 16));

        (IGameReader reader, _) = SupportedGames.Recognise(game)!.Value;
        GameSnapshot now = reader.Read()!;

        Assert.Equal(title, reader.Data.Title);
        Assert.Equal(16, reader.Data.BadgeCount);
        Pokemon pokemon = Assert.Single(now.Party);
        Assert.Equal(("Scout", Sentret, 4, 9, 16), (pokemon.Nickname, pokemon.Species, pokemon.Level, pokemon.Hp, pokemon.MaxHp));
        Assert.True(now.PlayerIsFree);

        game.Write(layout.MapStatus, [0]);
        Assert.Null(reader.Read());
    }

    [Fact]
    public void A_pokemon_is_still_itself_after_evolving_or_moving_to_the_pc()
    {
        (FakeGameBoy game, Gen2Layout layout) = Gen2Game("Pokemon Crystal");
        game.Write(layout.EvolutionsAndMoves + (Sentret - 1) * 2, [0x00, 0x7F]);
        game.Write(0x107F00, [1, 15, Furret, 0]);
        game.SetParty(layout.Party, PokemonShape.Gen2, ("Scout", Sentret, 14, 9, 40));
        IGameReader reader = Gen2Reader.TryCreate(game)!;
        string key = reader.Read()!.Party[0].Key;

        game.SetParty(layout.Party, PokemonShape.Gen2, ("Scout", Furret, 15, 9, 45));
        Assert.Equal(key, reader.Read()!.Party[0].Key);

        game.SetParty(layout.CurrentBox, PokemonShape.Gen2, ("Scout", Furret, 15, 0, 0));
        Assert.Equal(key, Assert.Single(reader.ReadBoxes()).Key);
    }

    [Fact]
    public void Renames_and_swaps_only_while_walking_around()
    {
        (FakeGameBoy game, Gen1Layout layout) = Gen1Game("Pokemon Red");
        game.SetParty(layout.Party, PokemonShape.Gen1, ("Biter", Rattata, 4, 9, 16), ("Chewer", Raticate, 20, 40, 50));
        IGameReader reader = Gen1Reader.TryCreate(game)!;
        IReadOnlyList<Pokemon> party = reader.Read()!.Party;

        Assert.True(reader.TryRename(party[0].Key, "Zippy"));
        Assert.True(reader.TrySwapParty(party[0].Key, party[1].Key));
        Assert.Equal([("Chewer", Raticate), ("Zippy", Rattata)], reader.Read()!.Party.Select(p => (p.Nickname, p.Species)));

        game.Write(layout.InBattle, [1]);
        Assert.False(reader.TryRename(party[0].Key, "Slow"));
        Assert.False(reader.TrySwapParty(party[0].Key, party[1].Key));
    }

    [Fact]
    public void Moves_pokemon_to_and_from_the_current_box()
    {
        (FakeGameBoy game, Gen2Layout layout) = Gen2Game("Pokemon Crystal");
        game.SetParty(layout.Party, PokemonShape.Gen2, ("Scout", Sentret, 14, 9, 40), ("Tall", Furret, 15, 30, 45));
        game.SetParty(layout.CurrentBox, PokemonShape.Gen2);
        IGameReader reader = Gen2Reader.TryCreate(game)!;
        string scout = reader.Read()!.Party[0].Key, tall = reader.Read()!.Party[1].Key;
        int current = reader.ReadStorage().ToList().FindIndex(b => b.CanMove);

        Assert.Equal(BoxMoveResult.OtherBox, reader.TryMove(new BoxMove(scout, null, current + 1))); // Nothing saved yet.
        Assert.Equal(BoxMoveResult.Done, reader.TryMove(new BoxMove(scout, null, current)));
        Assert.Equal(["Tall"], reader.Read()!.Party.Select(p => p.Nickname));
        Assert.Equal(("Scout", 14), reader.ReadStorage()[current].Slots[0] is { } boxed ? (boxed.Nickname, boxed.Level) : default);

        Assert.Equal(BoxMoveResult.Done, reader.TryMove(new BoxMove(tall, scout)));
        Assert.Equal(["Scout"], reader.Read()!.Party.Select(p => p.Nickname));
        Assert.Equal(BoxMoveResult.Done, reader.TryMove(new BoxMove(null, tall)));
        Assert.Equal(["Scout", "Tall"], reader.Read()!.Party.Select(p => p.Nickname));
        Assert.Empty(reader.ReadBoxes());

        game.Write(layout.Party.PokemonAt(0) + 1, [0x9E]);
        Assert.Equal(BoxMoveResult.HoldsMail, reader.TryMove(new BoxMove(scout, null, current)));
    }

    [Fact]
    public void Moving_pokemon_to_another_box_saves_a_second_generation_game()
    {
        const byte playerId = 0x12;
        const int other = 9;
        const uint savedParty = 0x01A865, savedBox = 0x03A000 + (other - 7) * 0x450;
        (FakeGameBoy game, Gen2Layout layout) = Gen2Game("Pokemon Crystal");
        game.Write(layout.Player, [0, playerId]);
        game.Write(Gen2Layout.SavedPlayer, [0, playerId]);
        game.Write(layout.SaveSum, [playerId, 0]);
        game.SetParty(layout.Party, PokemonShape.Gen2, ("Scout", Sentret, 14, 9, 40), ("Tall", Furret, 15, 30, 45));
        game.SetParty(layout.CurrentBox, PokemonShape.Gen2);
        IGameReader reader = Gen2Reader.TryCreate(game)!;
        string scout = reader.Read()!.Party[0].Key;

        Assert.All(reader.ReadStorage(), b => Assert.True(b.CanMove));
        Assert.Single(reader.ReadStorage(), b => !b.SavesGame);
        game.Write(layout.StepFlags, [0x20]);
        Assert.Equal(BoxMoveResult.Busy, reader.TryMove(new BoxMove(scout, null, other)));
        game.Write(layout.StepFlags, [0]);
        Assert.Equal(BoxMoveResult.Done, reader.TryMove(new BoxMove(scout, null, other)));

        Assert.Equal((1, Sentret), (game.ReadU8(savedBox), game.ReadU8(savedBox + 1)));
        Assert.Equal((1, Furret), (game.ReadU8(savedParty), game.ReadU8(savedParty + 1)));
        Assert.Equal(game.ReadU16(layout.SaveSum), game.ReadU16(layout.SecondSum));
        Assert.Equal(BoxMoveResult.Done, reader.TryMove(new BoxMove(null, scout)));
        Assert.Equal((0, 2), (game.ReadU8(savedBox), game.ReadU8(savedParty)));
    }

    [Fact]
    public void Moving_pokemon_to_another_box_saves_a_first_generation_game()
    {
        const byte playerId = 0x12, changedBox = 0x80;
        const int other = 7;
        const uint savedParty = 0x01AF2C, savedBox = 0x03A000 + (other - 6) * 0x462, boxSums = 0x03BA4C;
        (FakeGameBoy game, Gen1Layout layout) = Gen1Game("Pokemon Red");
        game.Write(layout.PlayerId, [0, playerId]);
        game.SetParty(layout.Party, PokemonShape.Gen1, ("Biter", Rattata, 4, 9, 16), ("Chewer", Raticate, 20, 40, 50));
        game.SetParty(layout.CurrentBox, PokemonShape.Gen1);
        IGameReader reader = Gen1Reader.TryCreate(game)!;
        string biter = reader.Read()!.Party[0].Key;

        Assert.Single(reader.ReadStorage()); // The rest do not exist until the player first changes box.
        game.Write(layout.BoxNumber, [changedBox]);
        Assert.Equal(12, reader.ReadStorage().Count);
        Assert.Equal(BoxMoveResult.OtherBox, reader.TryMove(new BoxMove(biter, null, other)));

        game.Write(Gen1Layout.SavedPlayerId, [0, playerId]);
        game.Write(Gen1Layout.SaveSum, [unchecked((byte)~playerId)]);
        Assert.Equal(BoxMoveResult.Done, reader.TryMove(new BoxMove(biter, null, other)));
        Assert.Equal((1, 1), (game.ReadU8(savedBox), game.ReadU8(savedParty)));
        Assert.NotEqual(0, game.ReadU8(boxSums));
        Assert.Equal(game.ReadU8(boxSums), game.ReadU8(boxSums + 1 + other - 6)); // Every other box is all zeros.
        Assert.Equal(9, reader.ReadStorage()[other].Slots[0] is { } boxed && reader.TryMove(new BoxMove(null, boxed.Key)) == BoxMoveResult.Done
            ? reader.Read()!.Party[1].Hp : 0);
    }

    [Fact]
    public void Notices_whether_a_wild_pokemon_was_caught()
    {
        (FakeGameBoy game, Gen2Layout layout) = Gen2Game("Pokemon Gold");
        game.SetParty(layout.Party, PokemonShape.Gen2, ("Scout", Sentret, 4, 9, 16));
        IGameReader reader = Gen2Reader.TryCreate(game)!;

        FightWild();
        Assert.Equal(BattleOutcome.Won, reader.Read()!.BattleOutcome);

        FightWild();
        game.SetParty(layout.Party, PokemonShape.Gen2, ("Scout", Sentret, 4, 9, 16), ("New", 16, 3, 10, 10));
        Assert.Equal(BattleOutcome.Caught, reader.Read()!.BattleOutcome);

        void FightWild()
        {
            byte[] enemy = new byte[20];
            enemy[0] = 16;
            BinaryPrimitives.WriteUInt16BigEndian(enemy.AsSpan(6), FakeGameBoy.DvsOf(slot: 1));
            enemy[13] = 3;
            enemy[17] = enemy[19] = 10;
            game.Write(layout.Enemy, enemy);
            game.Write(layout.BattleMode, [1]);
            reader.Read();
            Assert.Equal(16, reader.Read()!.Enemy!.Species);
            game.Write(layout.BattleMode, [0]);
        }
    }

    [Fact]
    public void First_generation_rules_change_the_code_and_put_it_back()
    {
        (FakeGameBoy game, Gen1Layout layout) = Gen1Game("Pokemon Red");
        uint check = layout.GainExperience + 0x20, ceiling = layout.GainExperience + 0xE0, candy = layout.UseVitamin + 0x80;
        game.Write(check, [0x79, 0xA7, 0xE1, 0xCA, 0x34, 0x72]);
        game.Write(ceiling, [0x16, 100]);
        game.Write(candy, [0x7E, 0xFE, 100, 0x28, 0x30]);
        for (uint ball = 0; ball < 4; ball++)
            game.Write(layout.UseItemTable + ball * 2, [0x87, 0x56]);
        game.Write(layout.UseItemNotTime, [0x21, 0, 0, 0x18, 0]);
        CheckRules(game, new Gen1Enforcer(game, Gen1Reader.TryCreate(game)!), () =>
        {
            Assert.Equal(0xC3, game.ReadU8(check + 3));
            Assert.Equal([0xFE, 20, 0xD2, 0x34, 0x72], game.Bytes((layout.GainExperience & 0xFF0000) | game.ReadU16(check + 4) + 10u, 5));
            Assert.Equal([0x16, 20], game.Bytes(ceiling, 2));
            Assert.Equal([0x7E, 0xFE, 20, 0x30, 0x30], game.Bytes(candy, 5));
            Assert.Equal((ushort)layout.UseItemNotTime, game.ReadU16(layout.UseItemTable + 2));
        });
    }

    [Theory]
    [InlineData("Pokemon Gold")]
    [InlineData("Pokemon Silver")]
    [InlineData("Pokemon Crystal")]
    public void Second_generation_rules_change_the_code_and_put_it_back(string title)
    {
        (FakeGameBoy game, Gen2Layout layout) = Gen2Game(title);
        uint check = layout.GainExperience + 0x20, ceiling = layout.GainExperience + 0xE0, bar = layout.AnimateExperience + 0x40, candy = layout.UseRareCandy + 8;
        const int table = 26, potion = 0x12;
        game.Write(check, [0x79, 0xA7, 0xC1, 0xCA, 0x34, 0x72]);
        game.Write(ceiling, [0x16, 100]);
        game.Write(bar, [0x16, 100]);
        game.Write(candy, [0x7E, 0xFE, 100, 0xD2, 0x83, 0x6E]);
        uint items = layout.UseItem + table;
        game.Write(layout.UseItem + 5, [0x3E, 1, 0xEA, 0xEC, 0xD0]);
        game.Write(layout.UseItem + 20, [0x3D, 0x21, CodeFinder.Low(items), CodeFinder.High(items), 0xEF, 0xC9]);
        foreach (uint ball in new uint[] { 1, 2, 4, 5 })
            game.Write(items + (ball - 1) * 2, [0xA2, 0x68]);
        game.Write(layout.UseItemNotTime, [0x21, 0, 0, 0x18, 0]);
        game.Write(layout.ItemAttributes + (potion - 1) * 7 + 6, [0x55]);
        CheckRules(game, new Gen2Enforcer(game, Gen2Reader.TryCreate(game)!), () =>
        {
            Assert.Equal(0xC3, game.ReadU8(check + 3));
            Assert.Equal([0xFE, 20, 0xD2, 0x34, 0x72], game.Bytes((layout.GainExperience & 0xFF0000) | game.ReadU16(check + 4) + 8u, 5));
            Assert.Equal([0x16, 20], game.Bytes(ceiling, 2));
            Assert.Equal([0x16, 20], game.Bytes(bar, 2));
            Assert.Equal([0x7E, 0xFE, 20, 0xD2], game.Bytes(candy, 4));
            Assert.Equal([0xAF, 0xEA, 0xEC, 0xD0, 0xC9], game.Bytes((items & 0xFF0000) | game.ReadU16(items), 5));
            Assert.Equal((ushort)layout.UseItemNotTime, game.ReadU16(items + (potion - 1) * 2));
        });
    }

    [Theory]
    [InlineData(0x0000, false, false, 0)]
    [InlineData(0x0003, false, false, 2)]
    [InlineData(0x001F, false, false, 4)]  // Jasmine before Chuck
    [InlineData(0x00FF, false, false, 8)]  // Karen
    [InlineData(0x00FF, false, true, 9)]   // Lance
    [InlineData(0x00FF, true, false, 10)]  // Lt. Surge
    [InlineData(0xFFFF, true, false, 18)]  // Red
    public void Second_generation_bosses_come_in_order(int badges, bool isChampion, bool beatKaren, int expected) =>
        Assert.Equal(expected, Gen2Tables.NextBoss(badges, isChampion, beatKaren, beatRed: false));

    [Fact]
    public void Nobody_is_left_after_red() => Assert.Null(Gen2Tables.NextBoss(0xFFFF, true, false, beatRed: true));

    [Fact]
    public void Leaves_other_games_alone()
    {
        var game = new FakeGameBoy();
        game.Write(0x134, "POKEMON RED"u8);
        Assert.Null(SupportedGames.Recognise(game)); // Such as a copy in another language.
    }

    private static void CheckRules(FakeGameBoy game, IRuleEnforcer enforcer, Action whileStrict)
    {
        Assert.Empty(enforcer.Unavailable);
        Dictionary<uint, byte> before = game.Contents;
        var strict = new Restrictions { LevelCap = 20, BlockPokeBalls = true, BlockBattleItems = true };

        enforcer.Apply(strict, Moments.InBattle);
        whileStrict();

        enforcer.Apply(new Restrictions(), Moments.InBattle);
        Assert.Equal(before, game.Contents);

        enforcer.Apply(strict with { LevelCap = 100 }, Moments.Free); // Items are fine between battles.
        Assert.Equal(before, game.Contents);
    }

    private static (FakeGameBoy, Gen1Layout) Gen1Game(string title)
    {
        Gen1Layout layout = Gen1Layout.All.Single(l => l.Title == title);
        var game = new FakeGameBoy();
        game.Write(0x134, System.Text.Encoding.ASCII.GetBytes(layout.Header));
        game.Write(layout.SpeciesNames, GameBoyText.Encode("RHYDON"));
        game.Write(layout.SpeciesNames + 6, [GameBoyText.Terminator]);
        game.Write(layout.PlayerName, [.. GameBoyText.Encode("RED"), GameBoyText.Terminator]);
        game.Write(layout.PlayerId, [0xA2, 0xB4]);
        game.Write(layout.ClockRunning, [1]);
        return (game, layout);
    }

    private static (FakeGameBoy, Gen2Layout) Gen2Game(string title)
    {
        Gen2Layout layout = Gen2Layout.All.Single(l => l.Title == title);
        var game = new FakeGameBoy();
        game.Write(0x134, System.Text.Encoding.ASCII.GetBytes(layout.Header));
        game.Write(layout.SpeciesNames, [.. GameBoyText.Encode("BULBASAUR"), GameBoyText.Terminator]);
        game.Write(layout.Player, [0xA2, 0xB4, .. GameBoyText.Encode("GOLD"), GameBoyText.Terminator]);
        game.Write(layout.MapStatus, [2]);
        return (game, layout);
    }

    /// <summary>Zero everywhere, apart from what a test writes.</summary>
    private sealed class FakeGameBoy : IGameMemory
    {
        private readonly Dictionary<uint, byte> _bytes = [];

        public Dictionary<uint, byte> Contents => _bytes.Where(b => b.Value != 0).ToDictionary();

        public static ushort DvsOf(int slot) => (ushort)(0x1234 + slot * 0x1111);

        public void Read(uint address, Span<byte> destination)
        {
            for (int i = 0; i < destination.Length; i++)
                destination[i] = _bytes.GetValueOrDefault(address + (uint)i);
        }

        public void Write(uint address, ReadOnlySpan<byte> data)
        {
            foreach (byte value in data)
                _bytes[address++] = value;
        }

        public byte[] Bytes(uint address, int count)
        {
            var bytes = new byte[count];
            Read(address, bytes);
            return bytes;
        }

        public void SetParty(PokemonList list, PokemonShape shape, params (string Name, int Species, int Level, int Hp, int MaxHp)[] party)
        {
            Write(list.Address, [(byte)party.Length]);
            for (int slot = 0; slot < party.Length; slot++)
            {
                (string name, int species, int level, int hp, int maxHp) = party[slot];
                var raw = new byte[shape.PartySize];
                raw[0] = (byte)species;
                raw[shape.BoxLevel] = raw[shape.Level] = (byte)level;
                BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(shape.TrainerId), 0xA2B4);
                BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(shape.Dvs), DvsOf(slot));
                BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(shape.Hp), (ushort)hp);
                BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(shape.MaxHp), (ushort)maxHp);
                Write(list.SpeciesOf(slot), [(byte)species]);
                Write(list.PokemonAt(slot), raw.AsSpan(0, list.PokemonSize));
                Write(list.NicknameOf(slot), [.. GameBoyText.Encode(name), GameBoyText.Terminator]);
            }
        }
    }
}
