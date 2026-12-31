using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Look;

/// <summary>Which console's menus the app looks like.</summary>
public enum MenuStyle
{
    GameBoy,
    Advance,
    Ds,
}

/// <summary>
/// Every colour of the app in one theme and style, worked out so that all text stays readable. The shades are the ones the
/// randomiser app uses. "On" means text on that colour.
/// </summary>
public sealed class MenuColours
{
    public MenuColours(MenuStyle style, AppTheme theme, bool isDark)
    {
        (Style, Theme, IsDark) = (style, theme, isDark);
        switch (style)
        {
            case MenuStyle.GameBoy: // Four shades, like the console.
                uint c0 = isDark ? Shade(0.45f, 0.09f) : Shade(0.35f, 0.975f), c1 = isDark ? Shade(0.5f, 0.17f) : Shade(0.75f, 0.83f);
                uint c2 = isDark ? Shade(0.6f, 0.62f) : Shade(0.75f, 0.40f), c3 = isDark ? Shade(0.5f, 0.93f) : Shade(0.5f, 0.09f);
                (Page, PageStripe, Card, Text) = (c1, c1, c0, c3);
                (FrameDark, Frame, FrameLight) = (c3, c2, c0);
                (Slot, SlotLow, OnSlot) = (c3, c3, c0);
                (Action, OnAction) = (c3, c0);
                (Bar, OnBar) = isDark ? (c0, c3) : (c3, c0);
                break;

            case MenuStyle.Advance:
                Page = isDark ? Shade(0.8f, 0.11f) : Shade(0.65f, 0.80f);
                PageStripe = isDark ? Shade(0.8f, 0.135f) : Shade(0.65f, 0.77f);
                Card = isDark ? Shade(0.3f, 0.16f) : 0xFFFBFBF6;
                Text = isDark ? 0xFFF2F4F0 : 0xFF26282D;
                FrameDark = Shade(0.8f, 0.20f);
                Frame = Under(isDark ? 0.5f : 0.75f, isDark ? 0.42f : 0.34f);
                FrameLight = Shade(0.75f, 0.62f);
                (Slot, SlotLow, OnSlot) = (Frame, Under(0.8f, 0.27f), Shades.White);
                (Action, OnAction) = (0xFFB03E10, Shades.White);
                (Bar, OnBar) = (FrameDark, Shades.White);
                break;

            default:
                Page = isDark ? Shade(0.35f, 0.13f) : Shade(0.5f, 0.90f);
                PageStripe = isDark ? Shade(0.35f, 0.155f) : Shade(0.5f, 0.87f);
                Card = isDark ? Shade(0.25f, 0.23f) : Shades.White;
                Text = isDark ? 0xFFF3F6F8 : 0xFF1D2026;
                Bar = FrameDark = isDark ? 0xFF05070A : 0xFF1D2026;
                OnBar = Shades.White;
                Frame = isDark ? Shade(0.3f, 0.48f) : Shade(0.3f, 0.70f);
                FrameLight = isDark ? Shade(0.9f, 0.70f) : Shade(0.9f, 0.86f);
                OnSlot = isDark ? 0xFF0B0D10 : Shades.White;
                bool isGrey = theme.Strength < 0.2f; // Goes further from the middle, or it would look switched off.
                Slot = SlotLow = isDark ? Shades.UntilReadable(theme.Hue, theme.Strength, isGrey ? 0.85f : 0.60f, 0.01f, OnSlot) : Under(1, isGrey ? 0.18f : 0.42f);
                (Action, OnAction) = (Slot, OnSlot);
                break;
        }

        Row = Shades.Mix(Card, Frame, isDark ? 0.22f : 0.14f);
        Track = isDark ? Shade(0.3f, 0.34f) : Shade(0.25f, 0.84f);
        float step = isDark ? 0.02f : -0.02f;
        ReadOnlySpan<uint> behind = [Page, PageStripe, Card, Row];
        Accent = Shades.UntilReadable(theme.Hue, theme.Strength * 0.85f, isDark ? 0.70f : 0.34f, step, behind);
        Good = Shades.UntilReadable(150, isDark ? 0.6f : 0.7f, isDark ? 0.6f : 0.30f, step, behind);
        Warning = Shades.UntilReadable(isDark ? 38 : 32, 0.95f, isDark ? 0.6f : 0.32f, step, behind);
        Bad = Shades.UntilReadable(4, isDark ? 0.95f : 0.75f, isDark ? 0.7f : 0.42f, step, behind);
        Muted = Text;
        for (float share = 0.35f; share > 0; share -= 0.05f)
        {
            uint faded = Shades.Mix(Text, Card, share);
            if (Shades.Contrast(faded, Page) < Shades.Readable || Shades.Contrast(faded, PageStripe) < Shades.Readable
                || Shades.Contrast(faded, Card) < Shades.Readable || Shades.Contrast(faded, Row) < Shades.Readable)
                continue;
            Muted = faded;
            break;
        }

        uint Shade(float strength, float lightness) => Shades.Hsl(theme.Hue, theme.Strength * strength, lightness);
        uint Under(float strength, float lightness) => Shades.UntilReadable(theme.Hue, theme.Strength * strength, lightness, -0.01f, Shades.White);
    }

    public MenuStyle Style { get; }
    public AppTheme Theme { get; }
    public bool IsDark { get; }

    /// <summary>Behind everything, with a second shade for its stripes.</summary>
    public uint Page { get; }
    public uint PageStripe { get; }

    /// <summary>Inside frames.</summary>
    public uint Card { get; }

    /// <summary>A button or row inside a frame.</summary>
    public uint Row { get; }

    /// <summary>Text on the page, cards and rows.</summary>
    public uint Text { get; }
    public uint Muted { get; }

    /// <summary>Headings and chosen things.</summary>
    public uint Accent { get; }
    public uint Good { get; }
    public uint Warning { get; }
    public uint Bad { get; }

    /// <summary>The outer line, main line and highlight of a frame.</summary>
    public uint FrameDark { get; }
    public uint Frame { get; }
    public uint FrameLight { get; }

    /// <summary>Filled buttons: upper and lower half.</summary>
    public uint Slot { get; }
    public uint SlotLow { get; }
    public uint OnSlot { get; }

    /// <summary>The main button.</summary>
    public uint Action { get; }
    public uint OnAction { get; }

    /// <summary>The bars at the top and bottom of the screen.</summary>
    public uint Bar { get; }
    public uint OnBar { get; }

    /// <summary>The empty part of an HP bar.</summary>
    public uint Track { get; }

    /// <summary>The filled part.</summary>
    /// <param name="health">From 0 to 1.</param>
    public uint Health(double health) => health > 0.5 ? IsDark ? 0xFF46C98B : 0xFF22A566 : health > 0.2 ? IsDark ? 0xFFF0B040 : 0xFFE09A14 : IsDark ? 0xFFF0605C : 0xFFD8403A;

    /// <summary>The filled part of a bar for experience.</summary>
    public uint Experience => IsDark ? 0xFF58B4F6 : 0xFF2C82D6;

    /// <summary>Behind the label of a condition, which is white.</summary>
    public static uint Behind(Condition condition) => condition switch
    {
        Condition.Asleep => 0xFF62646E,
        Condition.Poisoned or Condition.BadlyPoisoned => 0xFF8E3FA0,
        Condition.Burned => 0xFFB8361A,
        Condition.Frozen => 0xFF1F7391,
        _ => 0xFF856300,
    };

    public static MenuStyle StyleFor(GameConsole? console) => console switch
    {
        GameConsole.GameBoy => MenuStyle.GameBoy,
        GameConsole.GameBoyAdvance => MenuStyle.Advance,
        _ => MenuStyle.Ds,
    };
}
