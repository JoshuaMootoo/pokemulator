using Pokemulator.Core.Emulation;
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
    public void Drawings_have_straight_edges() =>
        Assert.All([PixelArt.Cursor, PixelArt.Cog, PixelArt.Palette, PixelArt.Swap, PixelArt.Cartridge(GameConsole.GameBoy),
            PixelArt.Cartridge(GameConsole.GameBoyAdvance), PixelArt.Cartridge(GameConsole.Ds)],
            rows => Assert.Single(rows.Select(r => r.Length).Distinct()));
}
