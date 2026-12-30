using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Games;

/// <summary>A part of the game's picture, in its own pixels.</summary>
public readonly record struct MenuArea(int Left, int Top, int Width, int Height)
{
    /// <summary>How far a point is outside, or 0 inside.</summary>
    public int DistanceTo(ScreenPoint point) => Math.Max(
        Math.Max(Left - point.X, point.X - (Left + Width - 1)),
        Math.Max(Math.Max(Top - point.Y, point.Y - (Top + Height - 1)), 0));
}

/// <summary>Something on a menu that can be tapped.</summary>
/// <param name="Id">Stays the same while the cursor moves.</param>
/// <param name="Next">The button that gets one step closer to choosing it.</param>
/// <param name="IsLast">Whether that button is the last one needed.</param>
public readonly record struct MenuChoice(int Id, MenuArea Area, GameKeys Next, bool IsLast);

/// <summary>The menu the game is waiting on.</summary>
/// <param name="Name">Tells menus apart, so that a tap meant for one never carries on in another.</param>
/// <param name="KeepsTaps">Whether taps that come too fast wait their turn, for typing. Elsewhere the newest replaces the others.</param>
public sealed record OpenMenu(string Name, IReadOnlyList<MenuChoice> Choices, bool KeepsTaps = false)
{
    private const int Reach = 5; // Fingers are not precise, and these pixels are small.

    /// <summary>The choice at a point, or just beside it.</summary>
    public MenuChoice? At(ScreenPoint point)
    {
        MenuChoice? nearest = null;
        int distance = Reach + 1;
        foreach (MenuChoice choice in Choices)
        {
            int away = choice.Area.DistanceTo(point);
            if (away < distance)
                (nearest, distance) = (choice, away);
        }
        return nearest;
    }

    public MenuChoice? Find(int id)
    {
        foreach (MenuChoice choice in Choices)
        {
            if (choice.Id == id)
                return choice;
        }
        return null;
    }
}
