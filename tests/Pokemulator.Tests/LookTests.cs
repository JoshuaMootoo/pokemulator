using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Gen3;
using Pokemulator.Core.Library;
using Pokemulator.Core.Look;

namespace Pokemulator.Tests;

public class LookTests
{
    [Theory]
    [InlineData(MenuStyle.GameBoy, false)]
    [InlineData(MenuStyle.GameBoy, true)]
    [InlineData(MenuStyle.Advance, false)]
    [InlineData(MenuStyle.Advance, true)]
    [InlineData(MenuStyle.Ds, false)]
    [InlineData(MenuStyle.Ds, true)]
    public void Text_can_be_read_in_every_theme(MenuStyle style, bool dark)
    {
        const double normal = 4.5;
        Assert.All(AppTheme.All, theme =>
        {
            var c = new MenuColours(style, theme, dark);
            foreach (uint behind in new[] { c.Page, c.PageStripe, c.Card, c.Row })
                Assert.All([c.Text, c.Muted, c.Accent, c.Good, c.Warning, c.Bad], text => Check(text, behind));
            Check(c.OnSlot, c.Slot);
            Check(c.OnSlot, c.SlotLow);
            Check(c.OnAction, c.Action);
            Check(c.OnBar, c.Bar);

            void Check(uint text, uint behind) => Assert.True(Shades.Contrast(text, behind) >= normal, $"{theme.Name}: {text:X8} on {behind:X8}");
        });
    }

    [Theory]
    [InlineData("Emerald", "Emerald")]
    [InlineData("Pokemon Unbound", "Unbound")]
    [InlineData("White 2", "White 2")]
    [InlineData(null, "Standard")]
    public void Each_game_has_its_theme(string? game, string theme) => Assert.Equal(theme, game is null ? AppTheme.ForGame(null) == AppTheme.Standard ? "Standard" : "" : AppTheme.ForGame(game).Name);

    [Fact]
    public void Choices_survive_saving()
    {
        foreach ((AppTheme? theme, _) in LookChoice.Themes)
        {
            foreach ((Brightness brightness, _) in LookChoice.Brightnesses)
            {
                foreach ((MenuStyle? style, _) in LookChoice.Styles)
                {
                    var choice = new LookChoice(theme, brightness, style);
                    Assert.Equal(choice, LookChoice.Parse(choice.ToString()));
                }
            }
        }
        Assert.Equal(new LookChoice(), LookChoice.Parse(null));
        Assert.Equal(new LookChoice(), LookChoice.Parse("No such game;7;9"));
    }

    [Fact]
    public void A_picked_theme_stays_whatever_is_played()
    {
        AppTheme ruby = AppTheme.Find("Ruby")!;
        var choice = new LookChoice(ruby, Brightness.Light);
        Assert.Equal(ruby, choice.For(null, deviceIsDark: true).Theme);
        Assert.False(choice.For(null, deviceIsDark: true).IsDark);
        Assert.True(new LookChoice(ruby, Brightness.Dark).For(null, deviceIsDark: false).IsDark);
    }

    [Fact]
    public void Every_condition_has_a_readable_label()
    {
        Assert.Equal([null, "SLP", "PSN", "PSN", "BRN", "FRZ", "PAR"], Enum.GetValues<Condition>().Select(c => c.Label()));
        Assert.All(Enum.GetValues<Condition>(), c => Assert.True(Shades.Contrast(Shades.White, MenuColours.Behind(c)) >= Shades.Readable, $"{c}"));
    }

    [Theory]
    [InlineData(0x00, Condition.None)]
    [InlineData(0x03, Condition.Asleep)]
    [InlineData(0x08, Condition.Poisoned)]
    [InlineData(0x10, Condition.Burned)]
    [InlineData(0x20, Condition.Frozen)]
    [InlineData(0x40, Condition.Paralysed)]
    [InlineData(0x80, Condition.BadlyPoisoned)]
    public void Reads_a_condition_from_the_party(byte stored, Condition condition)
    {
        byte[] data = PokemonBytes.Make(1000, 5, FakeRom.Mudkip, "Muddy");
        data[80] = stored;
        Assert.True(Gen3Pokemon.TryDecode(data, out Gen3Pokemon? pokemon));
        Assert.Equal(condition, pokemon!.Condition);
        Assert.True(Gen3Pokemon.TryDecode(data.AsSpan(0, Gen3Pokemon.BoxSize), out pokemon));
        Assert.Equal(Condition.None, pokemon!.Condition);
    }

    /// <remarks>The numbers are ones that Black and Black 2 had.</remarks>
    [Theory]
    [InlineData(0, 0u, Condition.None)]
    [InlineData(0, 1u, Condition.Paralysed)]
    [InlineData(1, 0x22u, Condition.Asleep)]
    [InlineData(2, 1u, Condition.Frozen)]
    [InlineData(3, 1u, Condition.Burned)]
    [InlineData(4, 1u, Condition.Poisoned)]
    [InlineData(4, 0x1E79u, Condition.BadlyPoisoned)]
    public void Reads_a_condition_during_a_fifth_generation_battle(int place, uint number, Condition condition)
    {
        var numbers = new uint[Conditions.BattleSize / 4];
        numbers[place] = number;
        Assert.Equal(condition, Conditions.FromBattle(System.Runtime.InteropServices.MemoryMarshal.AsBytes<uint>(numbers)));
    }

    [Fact]
    public void Drawings_have_straight_edges() =>
        Assert.All([PixelArt.Cursor, PixelArt.Cog, PixelArt.Palette, PixelArt.Swap, PixelArt.Cartridge(GameConsole.GameBoy),
            PixelArt.Cartridge(GameConsole.GameBoyAdvance), PixelArt.Cartridge(GameConsole.Ds)],
            rows => Assert.Single(rows.Select(r => r.Length).Distinct()));
}
