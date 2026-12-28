using Pokemulator.Core.Games;
using Pokemulator.Core.Gen3;

namespace Pokemulator.Tests;

public class Gen3PokemonTests
{
    [Fact]
    public void Decodes_every_block_order()
    {
        for (uint order = 0; order < 24; order++)
        {
            byte[] data = PokemonBytes.Make(24 * 98765 + order, 0xCAFE1234, FakeRom.Mudkip, "Muddy", 7, 3, 24, egg: order % 2 == 0);

            Assert.True(Gen3Pokemon.TryDecode(data, out Gen3Pokemon? pokemon));
            Assert.Equal(FakeRom.Mudkip, pokemon!.Species);
            Assert.Equal(order % 2 == 0, pokemon.IsEgg);
            Assert.Equal(("Muddy", 7, 3, 24), (pokemon.Nickname, pokemon.Level, pokemon.Hp, pokemon.MaxHp));
        }
    }

    [Fact]
    public void Rejects_a_half_written_pokemon()
    {
        byte[] data = PokemonBytes.Make(1, 2, FakeRom.Mudkip, "Muddy");
        data[40] ^= 0xFF;
        Assert.False(Gen3Pokemon.TryDecode(data, out _));
    }

    [Theory]
    [InlineData(0x00010008u, 0x00000001u, false)]
    [InlineData(0x00010007u, 0x00000001u, true)]
    public void Recognises_shinies(uint personality, uint trainerId, bool shiny)
    {
        byte[] data = PokemonBytes.Make(personality, trainerId, FakeRom.Mudkip, "Muddy");
        Gen3Pokemon.TryDecode(data, out Gen3Pokemon? pokemon);
        Assert.Equal(shiny, pokemon!.IsShiny);
    }

    [Fact]
    public void Shedinja_is_not_confused_with_its_ninjask()
    {
        Gen3Pokemon.TryDecode(PokemonBytes.Make(1, 2, 302, "A"), out Gen3Pokemon? ninjask);
        Gen3Pokemon.TryDecode(PokemonBytes.Make(1, 2, FakeRom.Shedinja, "B"), out Gen3Pokemon? shedinja);
        Assert.NotEqual(ninjask!.Key, shedinja!.Key);
    }

    [Theory]
    [InlineData("MT. PYRE", "Mt. Pyre")]
    [InlineData("HO-OH", "Ho-Oh")]
    [InlineData("FARFETCH’D", "Farfetch’d")]
    public void Title_cases_names(string raw, string expected) => Assert.Equal(expected, GameText.ToTitleCase(raw));

    [Fact]
    public void Leaves_out_placeholders_the_game_fills_in()
    {
        // The villains' base is stored as "[team] HIDEOUT", with the team name chosen while playing.
        byte[] raw = [0xFD, 0x07, .. FakeRom.Encode(" HIDEOUT", 10)];
        Assert.Equal("HIDEOUT", Gen3Text.Decode(raw));
    }

    [Fact]
    public void Text_leaves_out_control_codes()
    {
        // LITTLEROOT{NAME_END} TOWN, as Ruby and Sapphire have it.
        byte[] name = [.. FakeRom.Encode("LITTLEROOT", 10), 0xFC, 0x00, .. FakeRom.Encode(" TOWN", 6)];
        Assert.Equal("Littleroot Town", GameText.ToTitleCase(Gen3Text.Decode(name)));
    }
}
