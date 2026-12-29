namespace Pokemulator.Core.Library;

/// <summary>How the player wants their games listed.</summary>
public enum GameOrder
{
    Name,
    LastPlayed,
    Title,
    Generation,
}

/// <param name="Heading">Null when the games need none.</param>
public sealed record GameGroup(string? Heading, IReadOnlyList<Game> Games);

public static class GameOrders
{
    /// <summary>Every order, with what to call it.</summary>
    public static IReadOnlyList<(GameOrder Order, string Label)> All { get; } =
    [
        (GameOrder.Name, "Name"),
        (GameOrder.LastPlayed, "Last played"),
        (GameOrder.Title, "Game"),
        (GameOrder.Generation, "Generation"),
    ];

    /// <param name="games">Already in order of name, which decides between games that are otherwise equal.</param>
    public static IReadOnlyList<GameGroup> Arrange(this IReadOnlyList<Game> games, GameOrder order)
    {
        if (games.Count == 0)
            return [];
        if (order == GameOrder.Name)
            return [new GameGroup(null, games)];
        if (order == GameOrder.LastPlayed)
            return [new GameGroup(null, [.. games.OrderByDescending(g => g.LastPlayed)])];

        (Game Game, GameTitle? Title)[] titled = [.. games.Select(g => (g, GameTitle.Read(g.RomPath))).OrderBy(g => g.Item2?.Order ?? int.MaxValue)];
        return [.. titled
            .GroupBy(g => g.Title is not { } title ? "Other games" : order == GameOrder.Generation ? $"Generation {title.Generation}" : title.Name)
            .Select(g => new GameGroup(g.Key, [.. g.Select(t => t.Game)]))];
    }
}
