using GamesLauncher.Core.Model;

namespace GamesLauncher.Core.Filtering;

/// <summary>Chooses and orders the games the main list shows, and the text of each row.</summary>
public static class GameListFilter
{
    /// <summary>
    /// Games whose name or notes contain <paramref name="text"/> (trimmed, case ignored),
    /// sorted by name in the current culture. A null or blank filter keeps every game.
    /// </summary>
    public static IReadOnlyList<Game> Apply(IEnumerable<Game> games, string? text)
    {
        var filter = text?.Trim() ?? "";
        var matches = filter.Length == 0
            ? games
            : games.Where(g => Contains(g.DisplayName, filter) || Contains(g.Notes, filter));
        return matches.OrderBy(g => g.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>The row text: the name, followed by the status when the game needs attention.</summary>
    public static string RowText(Game game) => game.Status switch
    {
        GameStatus.NeedsConfirmation => $"{game.DisplayName}, please confirm program",
        GameStatus.Missing => $"{game.DisplayName}, missing",
        _ => game.DisplayName,
    };

    private static bool Contains(string? value, string filter) =>
        value is not null && value.Contains(filter, StringComparison.CurrentCultureIgnoreCase);
}
