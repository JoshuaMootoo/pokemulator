using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Gen3;
using static Pokemulator.Tests.FakeRom;

namespace Pokemulator.Tests;

/// <summary>Pokemon Unbound keeps its data differently from the original games, so it has a small stand-in of its own.</summary>
public class UnboundTests
{
    private const int FrozenHeights = 88, Route1 = 101, Vanillite = 0x27B, Snorunt = 361;
    private const uint Difficulty = 0x0203B532, Party = 0x02024284, FirstBox = 0x02029318;

    // A real level 7 Vanillite caught with a Master Ball and sent to the PC, with the trainer's details replaced.
    private const string PackedVanillite =
        "2846b35fcdab3412d0d5e2dde0e0dde8d9ff0202bbd5d5d5d5d5d5007b020000ac01000000320036a9d1100000000000000000650702cee5241d";

    [Fact]
    public void Is_recognised_by_its_region()
    {
        Assert.Equal("Pokemon Unbound", GameReader.TryCreate(new FakeUnbound())!.Data.Title);

        // Other hacks are made with the same engine.
        var other = new FakeUnbound();
        other.SetAreaName(FrozenHeights, "Pallet Town");
        Assert.Null(GameReader.TryCreate(other));
    }

    [Fact]
    public void Reads_pokemon_that_are_not_encrypted()
    {
        var game = new FakeUnbound();
        game.Write(Party, FakeUnbound.Make(Snorunt, "Frosty", level: 9, hp: 12, maxHp: 30));

        Pokemon pokemon = Assert.Single(GameReader.TryCreate(game)!.Read()!.Party);

        Assert.Equal((Snorunt, "Frosty", 9, 12, 30), (pokemon.Species, pokemon.Nickname, pokemon.Level, pokemon.Hp, pokemon.MaxHp));
    }

    [Fact]
    public void Reads_packed_boxes()
    {
        var game = new FakeUnbound();
        game.SetMoveNames((310, "Astonish"), (106, "Harden"), (269, "Taunt"));
        game.Write(FirstBox + 3 * Gen3Pokemon.PackedSize, Convert.FromHexString(PackedVanillite));
        GameReader reader = GameReader.TryCreate(game)!;

        Pokemon pokemon = Assert.Single(reader.ReadBoxes());

        Assert.Equal((Vanillite, "Vanillite"), (pokemon.Species, pokemon.Nickname));
        Assert.Equal(["Astonish", "Harden", "Taunt"], reader.ReadSheet(pokemon.Key)!.Moves.Select(m => m.Name));
    }

    [Fact]
    public void Moves_pokemon_in_and_out_of_packed_boxes()
    {
        const uint count = 0x02024029, lastBox = 0x02024638, lastBoxName = 0x02031658 - 11 * 9;
        var game = new FakeUnbound();
        byte[] packed = Convert.FromHexString(PackedVanillite);
        game.Write(FirstBox + Gen3Pokemon.PackedSize, packed);
        game.Write(FirstBox + 2 * Gen3Pokemon.PackedSize, packed.Select(b => (byte)(b ^ 1)).ToArray()); // A neighbour, to see that it is left alone.
        byte[] neighbour = game.Bytes(FirstBox + 2 * Gen3Pokemon.PackedSize, Gen3Pokemon.PackedSize);
        game.Write(Party, FakeUnbound.Make(Snorunt, "Frosty", level: 9, hp: 12, maxHp: 30));
        game.Write(count, [1]);
        game.Write(lastBoxName, Encode("Last", 9));
        GameReader reader = GameReader.TryCreate(game)!;
        string frosty = reader.Read()!.Party[0].Key, vanillite = reader.ReadStorage()[0].Slots[1]!.Key;

        Assert.Equal(BoxMoveResult.Done, reader.TryMove(new BoxMove(null, vanillite)));

        Assert.Equal([frosty, vanillite], reader.Read()!.Party.Select(p => p.Key));
        Assert.Equal(new byte[Gen3Pokemon.PackedSize], game.Bytes(FirstBox + Gen3Pokemon.PackedSize, Gen3Pokemon.PackedSize));
        Assert.Equal(neighbour, game.Bytes(FirstBox + 2 * Gen3Pokemon.PackedSize, Gen3Pokemon.PackedSize));

        Assert.Equal(BoxMoveResult.Done, reader.TryMove(new BoxMove(vanillite, null, Box: 24)));

        Assert.Equal(packed, game.Bytes(lastBox, packed.Length));
        Assert.Equal(("Last", vanillite), (reader.ReadStorage()[24].Name, reader.ReadStorage()[24].Slots[0]!.Key));
        Assert.Equal([frosty], reader.Read()!.Party.Select(p => p.Key));
        Assert.Equal(1, game.ReadU8(count));
    }

    [Fact]
    public void Lists_night_encounters_apart()
    {
        var game = new FakeUnbound();
        game.SetWalkingEncounters(FakeUnbound.DayTable, Route1, Snorunt);
        game.SetWalkingEncounters(FakeUnbound.NightTable, Route1, Vanillite);

        AreaEncounters route = Assert.Single(GameReader.TryCreate(game)!.Data.Encounters);

        Assert.Equal(Route1, route.Area);
        Assert.Equal([(EncounterMethod.Walking, Snorunt), (EncounterMethod.WalkingAtNight, Vanillite)],
            route.Wild.Select(w => (w.Method, w.Species)));
    }

    [Fact]
    public void Lists_swarms_raids_and_what_scripts_give()
    {
        const int seaport = 119;
        const uint pichu = 0x09E8EC25;
        var game = new FakeUnbound();
        game.SetWalkingEncounters(FakeUnbound.DayTable, Route1, Snorunt);
        game.SetScripts();
        game.Write(pichu + 1, [Vanillite & 0xFF, Vanillite >> 8, 50]);
        game.Write(UnboundSpecials.Swarms, [Route1, 0, Vanillite & 0xFF, Vanillite >> 8]);
        game.SetRaid(Route1, stars: 2, Snorunt, Vanillite);

        IReadOnlyList<AreaEncounters> areas = GameReader.TryCreate(game)!.Data.Encounters;

        AreaEncounters route = areas.Single(a => a.Area == Route1);
        Assert.Contains(new WildPokemon(EncounterMethod.WalkingInSwarm, Vanillite, 7, 9, 50), route.Wild);
        Assert.Equal([new(EncounterMethod.Raid, Snorunt, 25, 30, 50), new(EncounterMethod.Raid, Vanillite, 25, 30, 50)],
            route.Wild.Where(w => w.Method == EncounterMethod.Raid));
        Assert.Contains(areas.Single(a => a.Area == seaport).Special, s => (s.Kind, s.Species, s.Level) == (SpecialKind.Gift, Vanillite, 50));

        // Another version of the game, with its scripts somewhere else.
        game.Write(pichu, [0]);
        route = Assert.Single(GameReader.TryCreate(game)!.Data.Encounters);
        Assert.Equal([EncounterMethod.Walking], route.Wild.Select(w => w.Method));
    }

    [Fact]
    public void Level_caps_follow_the_difficulty()
    {
        var game = new FakeUnbound();
        game.SetTrainer(6, "Mirskle", 20);   // Difficult
        game.SetTrainer(719, "Mirskle", 16); // Vanilla
        game.SetTrainer(721, "Mirskle", 23); // Insane
        GameReader reader = GameReader.TryCreate(game)!;

        Assert.Equal(20, CapAt(0));
        Assert.Equal(16, CapAt(1));
        Assert.Equal(23, CapAt(3));

        int CapAt(byte difficulty)
        {
            game.Write(Difficulty, [difficulty]);
            return reader.Data.BossesOn(reader.Read()!.Difficulty)[0].TopLevel;
        }
    }

    [Fact]
    public void Rules_use_the_games_own_switches_and_put_them_back()
    {
        var game = new FakeUnbound();
        byte[] original = game.Code();
        var enforcer = new RuleEnforcer(game, GameReader.TryCreate(game)!);
        Assert.Equal(["no items in battle"], enforcer.Unavailable); // This stand-in has no code for items.

        enforcer.Apply(new Restrictions { LevelCap = 16, BlockPokeBalls = true, BlockBattleItems = true }, Moments.Free);

        Assert.Equal([0x10, 0x20, 0x70, 0x47], game.Bytes(FakeUnbound.LevelCap, 4));         // Return 16
        Assert.Equal([0x01, 0x20, 0x70, 0x47], game.Bytes(FakeUnbound.CatchingIsBlocked, 4)); // Return true

        enforcer.Apply(new Restrictions(), Moments.Free);

        Assert.Equal(original, game.Code());
    }

    private sealed class FakeUnbound : IGameMemory
    {
        public const uint LevelCap = 0x08A10474, CatchingIsBlocked = 0x089C9494, DayTable = 0x08B00000, NightTable = 0x08B01000;
        private const uint Experience = 0x089E15CC, RareCandy = 0x08A0461E;
        private const uint SpeciesNames = 0x08B10000, MoveNames = 0x08B20000, MapGroups = 0x08B02000, Maps = 0x08B02100, Blank = 0x08C00000;

        private readonly byte[] _rom = new byte[0x2000000], _ram = new byte[0x40000], _fastRam = new byte[0x8000];
        private readonly GameLayout _fireRed = GameLayouts.All.Single(l => l.Code == "BPRE" && l.Revisions.Contains((byte)0));
        private uint _free = 0x08D00000;

        public FakeUnbound()
        {
            "BPRE"u8.CopyTo(_rom.AsSpan(0xAC));

            // Where FireRed's code looks for each table. The ones no test fills in lead to an empty stretch.
            foreach (uint pointer in new uint[] { 0x080001BC, 0x080001C0, 0x080001C4, 0x080001C8, 0x080001CC, 0x08042F6C, 0x0803EA7C, 0x0803E828, 0x080D8510, 0x080E5440 })
                Write(pointer, BitConverter.GetBytes(Blank));
            Write(0x08000144, BitConverter.GetBytes(SpeciesNames));
            Write(0x08000148, BitConverter.GetBytes(MoveNames));
            Write(0x08082990, BitConverter.GetBytes(DayTable));
            Write(0x08A15668, BitConverter.GetBytes(NightTable));
            Write(0x0805524C, BitConverter.GetBytes(MapGroups));
            Write(MapGroups, BitConverter.GetBytes(Maps ^ 0x00B749DEu));
            Write(DayTable, [0xFF, 0xFF]);
            Write(NightTable, [0xFF, 0xFF]);

            Write(SpeciesNames + 11, Encode("Bulbasaur", 11));
            Write(SpeciesNames + Snorunt * 11, Encode("Snorunt", 11));
            Write(SpeciesNames + Vanillite * 11, Encode("Vanillite", 11));
            SetAreaName(FrozenHeights, "Frozen Heights");
            SetAreaName(Route1, "Route 1");

            Write(LevelCap, [0xF7, 0xB5, 0xB7, 0x20]);
            Write(CatchingIsBlocked, [0x10, 0xB5, 0x07, 0x48]);
            Write(Experience, [0x0C, 0xD0]);
            Write(RareCandy, [0x03, 0xD0]);

            Write(_fireRed.SaveBlock1, BitConverter.GetBytes(0x02025A00));
            Write(_fireRed.SaveBlock2, BitConverter.GetBytes(0x02024A54));
            Write(_fireRed.PokemonStorage, BitConverter.GetBytes(0x02029314));
            Write(0x02024A54, Encode("JOSH", 8));
            Write(0x02024A54 + 0x0A, BitConverter.GetBytes(0x1234ABCD));
            Write(_fireRed.Main + 4, BitConverter.GetBytes(_fireRed.Overworld | 1));
        }

        public void SetAreaName(int area, string name) =>
            Write(_fireRed.AreaNames + (uint)(area - 88) * 4, BitConverter.GetBytes(Store(Encode(name, 20))));

        public void SetMoveNames(params (int Move, string Name)[] moves)
        {
            foreach ((int move, string name) in moves)
                Write(MoveNames + (uint)move * 13, Encode(name, 13));
        }

        public void SetTrainer(int trainer, string name, byte level)
        {
            uint entry = _fireRed.Trainers + (uint)trainer * 40;
            Write(entry + 4, Encode(name, 12));
            Write(entry + 32, [1]);
            Write(entry + 36, BitConverter.GetBytes(Store([0, 0, level, 0, 0, 0, 0, 0])));
        }

        public void SetWalkingEncounters(uint table, int area, int species)
        {
            var header = new byte[0x1C];
            header[0x14] = (byte)area;
            Write(Maps, BitConverter.GetBytes(Store(header)));

            byte[] slots = [.. Enumerable.Repeat(new byte[] { 7, 9, (byte)species, (byte)(species >> 8) }, 12).SelectMany(s => s)];
            uint info = Store([20, 0, 0, 0, .. BitConverter.GetBytes(Store(slots))]);
            Write(table, [0, 0, 0, 0, .. BitConverter.GetBytes(info)]);
            Write(table + 20, [0xFF, 0xFF]);
        }

        /// <summary>Puts a command everywhere that the real game's scripts give a Pokemon or start a battle.</summary>
        public void SetScripts()
        {
            foreach ((uint address, byte command) in UnboundSpecials.Commands)
                Write(address, [command]);
        }

        public void SetRaid(int area, int stars, params int[] species)
        {
            byte[] raids = [.. species.SelectMany(s => (byte[])[(byte)s, (byte)(s >> 8), .. new byte[28]])];
            uint list = UnboundSpecials.Raids + (uint)(((area - UnboundSpecials.FirstRaidArea) * UnboundSpecials.RaidStars + stars) * 8);
            Write(list, [.. BitConverter.GetBytes(Store(raids)), (byte)species.Length, 0, 0, 0]);
            Write(UnboundSpecials.RaidLevels + (uint)stars * 2, [25, 30]);
        }

        public static byte[] Make(int species, string nickname, byte level, byte hp, byte maxHp)
        {
            var data = new byte[100];
            BinaryPrimitives.WriteUInt32LittleEndian(data, 77);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 0x1234ABCD);
            Encode(nickname, 10).CopyTo(data, 8);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(32), (ushort)species);
            (data[84], data[86], data[88]) = (level, hp, maxHp);
            return data;
        }

        public byte[] Code() => [.. Bytes(LevelCap, 4), .. Bytes(CatchingIsBlocked, 4), .. Bytes(Experience, 2), .. Bytes(RareCandy, 2)];

        public byte[] Bytes(uint address, int count)
        {
            var bytes = new byte[count];
            Read(address, bytes);
            return bytes;
        }

        public void Read(uint address, Span<byte> destination)
        {
            Span<byte> source = At(address, destination.Length);
            if (source.IsEmpty)
                destination.Clear();
            else
                source.CopyTo(destination);
        }

        public void Write(uint address, ReadOnlySpan<byte> data) => data.CopyTo(At(address, data.Length));

        private uint Store(byte[] data)
        {
            uint address = _free;
            Write(address, data);
            _free += (uint)(data.Length + 3) & ~3u;
            return address;
        }

        private Span<byte> At(uint address, int length) => (address >> 24) switch
        {
            2 => _ram.AsSpan((int)(address & 0x3FFFF), length),
            3 => _fastRam.AsSpan((int)(address & 0x7FFF), length),
            8 or 9 => _rom.AsSpan((int)(address & 0x1FFFFFF), length),
            _ => [],
        };
    }
}
