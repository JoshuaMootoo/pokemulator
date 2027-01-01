namespace Pokemulator.Core.Input;

/// <summary>How the phone is being held, which decides what goes where.</summary>
public enum ScreenShape
{
    /// <summary>A phone held upright: the run goes above the game, and the party, buttons and toolbar under it.</summary>
    Upright,

    /// <summary>A phone held sideways: the game fills the screen, with the buttons on top.</summary>
    Sideways,

    /// <summary>An unfolded phone or a tablet, either way up: the party goes beside the game and the buttons under both.</summary>
    Large,
}

/// <summary>A rectangle in pixels.</summary>
public readonly record struct Area(float Left, float Top, float Width, float Height)
{
    public float Right => Left + Width;
    public float Bottom => Top + Height;
}

/// <summary>What has to fit on the screen while playing.</summary>
/// <param name="Density">Pixels in one dp.</param>
/// <param name="GameHeight">For a DS game, both screens together.</param>
/// <param name="OneLarge">Whether one of the DS's screens is as big as a single one can be, and the other small, out of its way.</param>
public readonly record struct PlayContents(ScreenShape Shape, float Density, int GameWidth, int GameHeight, bool HasTwoScreens, bool HasParty,
    bool OneLarge = false);

/// <summary>Where everything goes while playing, before the player's own changes.</summary>
/// <param name="Status">Where the player is and how the run goes. Has no size when that is somewhere else, or there is no room.</param>
/// <param name="Screens">The game's picture, or the DS's upper and lower screens. With one large, that one and then the small one.</param>
/// <param name="Party">Has no size when there is no party to show.</param>
/// <param name="Tracker">On a large screen, all of it: the tracker pops up in the middle.</param>
public sealed record PlayLayout(Area Status, Area Toolbar, Area Party, Area Buttons, Area Tracker, IReadOnlyList<Area> Screens)
{
    /// <summary>In dp, as is everything below.</summary>
    private const float ToolbarHeight = 48, LargeToolbarHeight = 56, StatusHeight = 52;

    /// <summary>The party in two rows, or in one where the screen is too short for that.</summary>
    public const float PartyHeight = 116, PartyStripHeight = 60;

    /// <summary>How wide the small one of a DS's two screens is.</summary>
    private const float SmallScreenWidth = 104, SmallScreenGap = 6;

    /// <summary>On a large screen the buttons get this much height before the game gets any.</summary>
    private const float LargeButtonsHeight = 320;

    private const float SideWidth = 230, SideHeight = 380;

    /// <summary>The narrowest side a screen needs to count as large. Android draws the line for tablets here too.</summary>
    public const int LargeWidth = 600;

    public static ScreenShape ShapeOf(int smallestWidthDp, bool landscape) =>
        smallestWidthDp >= LargeWidth ? ScreenShape.Large : landscape ? ScreenShape.Sideways : ScreenShape.Upright;

    /// <summary>The length that button sizes and places are multiples of.</summary>
    public static float ButtonUnit(ScreenShape shape, float density, float width, float height)
    {
        float unit = Math.Min(width / 9, height / 7);
        return shape switch
        {
            ScreenShape.Sideways => Math.Min(unit, 52 * density),
            ScreenShape.Large => Math.Min(unit, 64 * density),
            _ => unit,
        };
    }

    public static PlayLayout For(float width, float height, PlayContents contents) => contents.Shape switch
    {
        ScreenShape.Sideways => Sideways(width, height, contents),
        ScreenShape.Large => Large(width, height, contents),
        _ => Upright(width, height, contents),
    };

    private static PlayLayout Upright(float width, float height, PlayContents contents)
    {
        float bar = ToolbarHeight * contents.Density, room = height - bar;
        // Taller pictures than the Game Boy Advance's give way on wide screens, so there is still room for the buttons.
        float most = HasBothLarge(contents) ? room * 0.55f : Math.Max(width * 2 / 3, room / 2);
        float game = Math.Min(room, Math.Min(width * HeightOf(contents) / contents.GameWidth, most));
        float status = contents.HasParty ? StatusHeight * contents.Density : 0, party = contents.HasParty ? PartyHeight * contents.Density : 0;
        if (room - game - status - party < width * 7 / 9) // The height that lets the buttons be as big as the width does.
            (status, party) = (0, contents.HasParty ? PartyStripHeight * contents.Density : 0);
        float under = status + game;
        var buttons = new Area(0, under + party, width, room - under - party);
        return new PlayLayout(
            new Area(0, 0, width, status),
            new Area(0, room, width, bar),
            new Area(0, under, width, party),
            buttons,
            new Area(0, 0, width, room),
            PlaceScreens(new Area(0, status, width, game), contents, buttons));
    }

    private static PlayLayout Sideways(float width, float height, PlayContents contents)
    {
        var all = new Area(0, 0, width, height);
        float bar = ToolbarHeight * contents.Density;
        Area room = all;
        if (contents.HasTwoScreens)
        {
            // The lower screen is touched, so nothing may cover it.
            float side = ButtonUnit(contents.Shape, contents.Density, width, height) * 4;
            room = new Area(side, 0, width - side * 2, height);
            float tallest = HeightOf(PlaceLarge(room with { Height = height - bar }, contents));
            // In the middle, but never under the bar at the top.
            float top = Math.Max((height - tallest) / 2, bar);
            room = room with { Top = top, Height = tallest };
        }
        float small = (SmallScreenWidth + SmallScreenGap * 2) * contents.Density;
        return new PlayLayout(default, new Area(0, 0, width, bar), default, all, all with { Width = width / 2 },
            PlaceScreens(room, contents, new Area(0, 0, small, height)));
    }

    private static PlayLayout Large(float width, float height, PlayContents contents)
    {
        float bar = LargeToolbarHeight * contents.Density, room = height - bar;
        float side = contents.HasParty ? Math.Min(SideWidth * contents.Density, width * 0.35f) : 0;
        float most = Math.Max(room - LargeButtonsHeight * contents.Density, room * 0.4f);
        float picture = HeightOf(PlaceLarge(new Area(0, 0, width - side, most), contents));
        float game = Math.Min(most, Math.Max(picture, contents.HasParty ? SideHeight * contents.Density : 0));
        float under = bar + game;
        var buttons = new Area(0, under, width, height - under);
        return new PlayLayout(
            default,
            new Area(0, 0, width, bar),
            new Area(width - side, bar, side, contents.HasParty ? game : 0),
            buttons,
            new Area(0, 0, width, height),
            PlaceScreens(new Area(0, bar, width - side, game), contents, buttons));
    }

    private static float HeightOf(Area[] screens) => screens.Max(s => s.Bottom) - screens.Min(s => s.Top);

    private static bool HasBothLarge(PlayContents contents) => contents is { HasTwoScreens: true, OneLarge: false };

    /// <summary>Of everything that is shown large.</summary>
    private static float HeightOf(PlayContents contents) => contents is { HasTwoScreens: true, OneLarge: true } ? contents.GameHeight / 2f : contents.GameHeight;

    /// <param name="aside">Where the small screen goes, in the middle at the top. The buttons leave a gap there.</param>
    private static Area[] PlaceScreens(Area room, PlayContents contents, Area aside)
    {
        Area[] large = PlaceLarge(room, contents);
        if (contents is not { HasTwoScreens: true, OneLarge: true })
            return large;
        float gap = SmallScreenGap * contents.Density, width = SmallScreenWidth * contents.Density;
        return [.. large, new Area(aside.Left + (aside.Width - width) / 2, aside.Top + gap, width, width * HeightOf(contents) / contents.GameWidth)];
    }

    /// <summary>As large as fits. A DS game's screens go one above the other or side by side, whichever makes them bigger.</summary>
    private static Area[] PlaceLarge(Area room, PlayContents contents)
    {
        float middleX = room.Left + room.Width / 2, middleY = room.Top + room.Height / 2;
        float stacked = Math.Min(room.Width / contents.GameWidth, room.Height / HeightOf(contents));
        if (!HasBothLarge(contents))
            return [Centred(middleX, middleY, contents.GameWidth * stacked, HeightOf(contents) * stacked)];

        float one = contents.GameHeight / 2f;
        float beside = Math.Min(room.Width / (contents.GameWidth * 2), room.Height / one);
        float size = Math.Max(stacked, beside), w = contents.GameWidth * size, h = one * size;
        return beside > stacked
            ? [Centred(middleX - w / 2, middleY, w, h), Centred(middleX + w / 2, middleY, w, h)]
            : [Centred(middleX, middleY - h / 2, w, h), Centred(middleX, middleY + h / 2, w, h)];

        static Area Centred(float x, float y, float w, float h) => new(x - w / 2, y - h / 2, w, h);
    }
}
