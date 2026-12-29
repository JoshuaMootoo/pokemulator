using Pokemulator.Core.Input;

namespace Pokemulator.Tests;

public class PlayLayoutTests
{
    private const float Density = 2.625f;

    // The space inside the status and navigation bars.
    private static readonly (float Width, float Height) Folded = (1080, 2415), Unfolded = (1968, 2079), UnfoldedSideways = (2184, 1863);

    private static PlayContents Contents(ScreenShape shape, int width = 240, int height = 160, bool ds = false, bool party = true) =>
        new(shape, Density, width, height, ds, party);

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
    public void Folded_layouts_stay_as_they_were()
    {
        PlayLayout upright = PlayLayout.For(1080, 2415, Contents(ScreenShape.Upright));
        Assert.Equal(new Area(0, 126, 1080, 720), upright.Screens[0]);
        Assert.Equal(846, upright.Party.Top);
        Assert.Equal(846 + 60 * Density, upright.Buttons.Top);

        PlayLayout sideways = PlayLayout.For(2415, 1080, Contents(ScreenShape.Sideways, party: false));
        Assert.Equal(new Area(397.5f, 0, 1620, 1080), sideways.Screens[0]);

        PlayLayout ds = PlayLayout.For(2415, 1080, Contents(ScreenShape.Sideways, 256, 384, ds: true, party: false));
        Assert.Equal(2, ds.Screens.Count);
        Assert.All(ds.Screens, s => Assert.True(s.Top >= 126 && s.Bottom <= 1080));
    }

    [Fact]
    public void Moved_things_stay_inside()
    {
        Assert.Equal(new ButtonPlace(50, 950, 1), ButtonPlace.Fit(-10, 2000, 1, 100, 100, 1000, 1000));
        Assert.Equal(new ButtonPlace(500, 500, 1.25f), ButtonPlace.Fit(500, 500, 2, 800, 400, 1000, 1000));
    }
}
