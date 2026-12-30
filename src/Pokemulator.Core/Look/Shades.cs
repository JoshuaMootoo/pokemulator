namespace Pokemulator.Core.Look;

/// <summary>Sums with colours, which are all 0xAARRGGBB.</summary>
public static class Shades
{
    /// <summary>The least contrast text may have with what is behind it. 4.5 is the usual limit.</summary>
    public const double Readable = 4.6;

    public const uint White = 0xFFFFFFFF;

    /// <param name="hue">From 0 to 360. The others are from 0 to 1.</param>
    public static uint Hsl(float hue, float strength, float lightness)
    {
        float c = (1 - Math.Abs(2 * lightness - 1)) * strength, x = c * (1 - Math.Abs(hue / 60 % 2 - 1)), m = lightness - c / 2;
        (float r, float g, float b) = ((int)(hue / 60) % 6) switch
        {
            0 => (c, x, 0f),
            1 => (x, c, 0f),
            2 => (0f, c, x),
            3 => (0f, x, c),
            4 => (x, 0f, c),
            _ => (c, 0f, x),
        };
        return 0xFF000000 | Channel(r) << 16 | Channel(g) << 8 | Channel(b);

        uint Channel(float value) => (uint)Math.Clamp((int)Math.Round((value + m) * 255), 0, 255);
    }

    /// <summary>From 1, for the same colour, to 21, for black on white.</summary>
    public static double Contrast(uint a, uint b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>A colour part of the way from one to another.</summary>
    public static uint Mix(uint from, uint to, float share)
    {
        return 0xFF000000 | Channel(16) << 16 | Channel(8) << 8 | Channel(0);

        uint Channel(int shift)
        {
            float a = from >> shift & 255, b = to >> shift & 255;
            return (uint)Math.Round(a + (b - a) * share);
        }
    }

    /// <summary>Makes a colour lighter or darker, a step at a time, until it is readable on all of the others.</summary>
    internal static uint UntilReadable(float hue, float strength, float lightness, float step, params ReadOnlySpan<uint> behind)
    {
        while (true)
        {
            uint colour = Hsl(hue, Math.Min(1, strength), lightness);
            bool readable = true;
            foreach (uint other in behind)
                readable &= Contrast(colour, other) >= Readable;
            if (readable || lightness is <= 0 or >= 1)
                return colour;
            lightness = Math.Clamp(lightness + step, 0, 1);
        }
    }

    private static double Luminance(uint colour)
    {
        return 0.2126 * Linear(colour >> 16 & 255) + 0.7152 * Linear(colour >> 8 & 255) + 0.0722 * Linear(colour & 255);

        static double Linear(uint channel)
        {
            double value = channel / 255.0;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
    }
}
