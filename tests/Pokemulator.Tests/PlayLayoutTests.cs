using Pokemulator.Core.Input;

namespace Pokemulator.Tests;

public class PlayLayoutTests
{
    private const float Density = 2.625f;

    // The space inside the status and navigation bars.
    private static readonly (float Width, float Height) Folded = (1080, 2415), Unfolded = (1968, 2079), UnfoldedSideways = (2184, 1863);

    private static PlayContents Contents(ScreenShape shape, int width = 240, int height = 160, bool ds = false, bool party = true, bool oneLarge = false) =>
        new(shape, Density, width, height, ds, party, oneLarge);

    [Theory]
    [InlineData(411, false, ScreenShape.Upright)]
    [InlineData(411, true, ScreenShape.Sideways)]
    [InlineData(750, false, ScreenShape.Large)]
    [InlineData(750, true, ScreenShape.Large)]
    public void The_shape_follows_the_narrowest_side(int smallest, bool landscape, ScreenShape expected) =>
        Assert.Equal(expected, PlayLayout.ShapeOf(smallest, landscape));

    [Theory]
    [InlineData(240, 160, false, true)]
    [InlineData(160, 144, false, true)]
    [InlineData(240, 160, false, false)]
    [InlineData(256, 384, true, false)]
    public void Unfolding_makes_nothing_smaller_or_overlap(int width, int height, bool ds, bool party)
    {
        PlayLayout folded = PlayLayout.For(Folded.Width, Folded.Height, Contents(ScreenShape.Upright, width, height, ds, party));
        float before = PlayLayout.ButtonUnit(ScreenShape.Upright, Density, folded.Buttons.Width, folded.Buttons.Height);
        foreach ((float w, float h) in new[] { Unfolded, UnfoldedSideways })
        {
            PlayLayout open = PlayLayout.For(w, h, Contents(ScreenShape.Large, width, height, ds, party));
            float unit = PlayLayout.ButtonUnit(ScreenShape.Large, Density, open.Buttons.Width, open.Buttons.Height);
            Assert.True(unit >= before * 0.99f, $"Buttons went from {before} to {unit}");
            Assert.Equal(h, open.Buttons.Bottom, 1f);
            Assert.All(open.Screens, s =>
            {
                Assert.InRange(s.Left, -0.5f, w);
                Assert.True(s.Top >= open.Toolbar.Bottom - 0.5f && s.Bottom <= open.Buttons.Top + 0.5f);
                Assert.True(s.Right <= (party ? open.Party.Left : w) + 0.5f);
                // In inches, because the inner screen's pixels are bigger.
                Assert.True(s.Width / 367 >= folded.Screens[0].Width / 422, $"The picture went from {folded.Screens[0].Width} to {s.Width}");
            });
        }
    }

    [Fact]
    public void Folded_layouts()
    {
        PlayLayout upright = PlayLayout.For(1080, 2415, Contents(ScreenShape.Upright));
        Assert.Equal(new Area(0, 136.5f, 1080, 720), upright.Screens[0]);
        Assert.Equal(new Area(0, 856.5f, 1080, 116 * Density), upright.Party);
        Assert.Equal(upright.Party.Bottom, upright.Buttons.Top);
        Assert.Equal(upright.Buttons.Bottom, upright.Toolbar.Top);
        Assert.Equal(2415, upright.Toolbar.Bottom);

        // A short phone keeps its big buttons, with the party in one row and nothing above the game.
        PlayLayout shorter = PlayLayout.For(1080, 1800, Contents(ScreenShape.Upright));
        Assert.Equal((0, 60 * Density, 0), (shorter.Status.Height, shorter.Party.Height, shorter.Screens[0].Top));

        PlayLayout sideways = PlayLayout.For(2415, 1080, Contents(ScreenShape.Sideways, party: false));
        Assert.Equal(new Area(397.5f, 0, 1620, 1080), sideways.Screens[0]);

        PlayLayout ds = PlayLayout.For(2415, 1080, Contents(ScreenShape.Sideways, 256, 384, ds: true, party: false));
        Assert.Equal(2, ds.Screens.Count);
        Assert.All(ds.Screens, s => Assert.True(s.Top >= 126 && s.Bottom <= 1080));
    }

    /// <summary>The other screen may not cover the large one, which can be the one that is touched, nor the buttons.</summary>
    [Theory]
    [InlineData(ScreenShape.Upright, 1080, 2415)]
    [InlineData(ScreenShape.Upright, 1080, 1800)]
    [InlineData(ScreenShape.Sideways, 2415, 1080)]
    [InlineData(ScreenShape.Large, 1968, 2079)]
    [InlineData(ScreenShape.Large, 2184, 1863)]
    public void One_DS_screen_is_larger_alone(ScreenShape shape, int width, int height)
    {
        PlayLayout both = PlayLayout.For(width, height, Contents(shape, 256, 384, ds: true));
        PlayLayout one = PlayLayout.For(width, height, Contents(shape, 256, 384, ds: true, oneLarge: true));
        Area large = one.Screens[0], small = one.Screens[1];
        Assert.True(large.Width > both.Screens[0].Width, $"It went from {both.Screens[0].Width} to {large.Width}");
        Assert.All(one.Screens, s => Assert.Equal(192f / 256, s.Height / s.Width, 0.001f));
        Assert.False(small.Left < large.Right && large.Left < small.Right && small.Top < large.Bottom && large.Top < small.Bottom);
        if (shape == ScreenShape.Sideways)
        {
            Assert.True(large.Top >= one.Toolbar.Bottom);
            return;
        }
        // L and R end 2.7 button units from the sides.
        float shoulders = PlayLayout.ButtonUnit(shape, Density, one.Buttons.Width, one.Buttons.Height) * 2.7f;
        Assert.InRange(small.Left, shoulders, width - shoulders - small.Width);
    }

    [Fact]
    public void Moved_things_stay_inside()
    {
        Assert.Equal(new ButtonPlace(50, 950, 1), ButtonPlace.Fit(-10, 2000, 1, 100, 100, 1000, 1000));
        Assert.Equal(new ButtonPlace(500, 500, 1.25f), ButtonPlace.Fit(500, 500, 2, 800, 400, 1000, 1000));
    }
}
