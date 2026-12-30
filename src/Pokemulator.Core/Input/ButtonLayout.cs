using System.Globalization;

namespace Pokemulator.Core.Input;

/// <summary>Where an on-screen button is. X and Y are its centre, from 0 to 1 across the area.</summary>
public readonly record struct ButtonPlace(float X, float Y, float Scale)
{
    /// <summary>The nearest place, in pixels, that keeps something of a given size wholly inside an area.</summary>
    /// <param name="width">Before scaling, like <paramref name="height"/>.</param>
    public static ButtonPlace Fit(float x, float y, float scale, float width, float height, float areaWidth, float areaHeight)
    {
        float largest = Math.Min(ButtonLayout.LargestScale, Math.Min(areaWidth / width, areaHeight / height));
        scale = Math.Clamp(scale, Math.Min(ButtonLayout.SmallestScale, largest), largest);
        float halfWidth = width * scale / 2, halfHeight = height * scale / 2;
        return new ButtonPlace(
            Math.Clamp(x, halfWidth, Math.Max(halfWidth, areaWidth - halfWidth)),
            Math.Clamp(y, halfHeight, Math.Max(halfHeight, areaHeight - halfHeight)),
            scale);
    }
}

/// <summary>The player's changes to the on-screen buttons and the game's picture. Anything not in here stays where the app puts it.</summary>
public sealed class ButtonLayout
{
    public const float SmallestScale = 0.5f, LargestScale = 2f;
    public const float FaintestOpacity = 0.1f;

    private const string Edition = nameof(Edition);
    private const int LatestEdition = 2;

    private readonly Dictionary<string, ButtonPlace> _places = [];

    /// <summary>From 0 to 1, or null for the app's own choice.</summary>
    public float? Opacity { get; set; }

    /// <summary>
    /// Whether the player arranged this while Select and Start were in the middle of the picture sideways. They stay there
    /// until the layout is reset, so that nothing the player arranged around them moves.
    /// </summary>
    public bool HasCentredMenuButtons { get; private set; }

    public ButtonPlace? this[string button]
    {
        get => _places.TryGetValue(button, out ButtonPlace place) ? place : null;
        set
        {
            if (value is { } place)
                _places[button] = place;
            else
                _places.Remove(button);
        }
    }

    public void Reset()
    {
        _places.Clear();
        Opacity = null;
        HasCentredMenuButtons = false;
    }

    /// <summary>Reads what <see cref="ToString"/> wrote, skipping anything damaged.</summary>
    public static ButtonLayout Parse(string? text)
    {
        var layout = new ButtonLayout();
        bool isLatest = false;
        foreach (string entry in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = entry.Split('=');
            if (parts.Length != 2)
                continue;
            float[] numbers = [.. parts[1].Split(',').Select(n =>
                float.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : float.NaN)];
            if (numbers.Any(n => !float.IsFinite(n)))
                continue;
            if (parts[0] == nameof(Opacity) && numbers.Length == 1)
                layout.Opacity = Math.Clamp(numbers[0], FaintestOpacity, 1);
            else if (parts[0] == Edition)
                isLatest = numbers is [>= LatestEdition];
            else if (numbers.Length == 3)
                layout[parts[0]] = new ButtonPlace(Math.Clamp(numbers[0], 0, 1), Math.Clamp(numbers[1], 0, 1),
                    Math.Clamp(numbers[2], SmallestScale, LargestScale));
        }
        layout.HasCentredMenuButtons = !isLatest && layout._places.Count > 0;
        return layout;
    }

    public override string ToString()
    {
        IEnumerable<string> entries = _places.Select(p =>
            string.Create(CultureInfo.InvariantCulture, $"{p.Key}={p.Value.X},{p.Value.Y},{p.Value.Scale}"));
        if (_places.Count > 0 && !HasCentredMenuButtons)
            entries = entries.Append($"{Edition}={LatestEdition}");
        if (Opacity is { } opacity)
            entries = entries.Append(string.Create(CultureInfo.InvariantCulture, $"{nameof(Opacity)}={opacity}"));
        return string.Join(';', entries);
    }
}
