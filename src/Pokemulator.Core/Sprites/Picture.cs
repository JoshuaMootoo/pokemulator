namespace Pokemulator.Core.Sprites;

/// <summary>Which picture of a Pokemon is wanted.</summary>
/// <param name="Form">For Unown, which letter, with A as zero.</param>
public readonly record struct SpriteKey(int Species, int Form = 0, bool IsShiny = false, bool IsEgg = false);

/// <summary>A small picture, a row at a time from the top. Each colour is 0xAARRGGBB, and zero is see-through.</summary>
public sealed record Picture(int Width, int Height, int[] Pixels)
{
    /// <summary>An egg drawn for these apps. The games' own eggs are not kept with the other Pokemon.</summary>
    public static Picture Egg { get; } = Draw(
    [
        "......kkkk......",
        "....kkwwwwkk....",
        "...kwwwwwwwwk...",
        "..kwwwwwwwggwk..",
        "..kwggwwwwggwk..",
        ".kwggggwwwwwwsk.",
        ".kwggggwwwwwwsk.",
        "kwwwggwwwwwwwwsk",
        "kwwwwwwwgggwwwsk",
        "kwwwwwwgggggwwsk",
        "kwwwwwwgggggwssk",
        "kwwggwwwgggwwssk",
        ".kwggwwwwwwwssk.",
        ".kswwwwwwwwsssk.",
        "..kssswwwssssk..",
        "...kkssssssk....",
        ".....kkkkkk.....",
    ], letter => letter switch { 'k' => 0xFF3A3A40, 'w' => 0xFFFBF6E6, 'g' => 0xFF6FBF73, 's' => 0xFFDCCFAE, _ => 0 });

    public static Picture Draw(IReadOnlyList<string> rows, Func<char, uint> colourOf) =>
        new(rows[0].Length, rows.Count, [.. rows.SelectMany(row => row.Select(letter => letter == '.' ? 0 : (int)colourOf(letter)))]);

    /// <summary>The same without the empty space around it, or null if there is nothing else.</summary>
    internal Picture? Trim()
    {
        int left = Width, right = -1, top = Height, bottom = -1;
        for (int i = 0; i < Pixels.Length; i++)
        {
            if (Pixels[i] == 0)
                continue;
            int x = i % Width, y = i / Width;
            (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
        }
        if (right < 0)
            return null;
        var pixels = new int[(right - left + 1) * (bottom - top + 1)];
        for (int y = top; y <= bottom; y++)
            Pixels.AsSpan(y * Width + left, right - left + 1).CopyTo(pixels.AsSpan((y - top) * (right - left + 1)));
        return new Picture(right - left + 1, bottom - top + 1, pixels);
    }

    /// <summary>Makes the background see-through where its colour is also used inside the Pokemon, by starting from the edges.</summary>
    internal Picture WithoutBackground(int background)
    {
        int[] pixels = [.. Pixels];
        var waiting = new Stack<int>();
        for (int x = 0; x < Width; x++)
        {
            waiting.Push(x);
            waiting.Push((Height - 1) * Width + x);
        }
        for (int y = 0; y < Height; y++)
        {
            waiting.Push(y * Width);
            waiting.Push(y * Width + Width - 1);
        }
        while (waiting.TryPop(out int at))
        {
            if (pixels[at] != background)
                continue;
            pixels[at] = 0;
            int x = at % Width;
            if (x > 0)
                waiting.Push(at - 1);
            if (x < Width - 1)
                waiting.Push(at + 1);
            if (at >= Width)
                waiting.Push(at - Width);
            if (at < pixels.Length - Width)
                waiting.Push(at + Width);
        }
        return this with { Pixels = pixels };
    }
}
