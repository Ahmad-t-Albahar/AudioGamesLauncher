using System.Globalization;
using GamesLauncher.Core.Filtering;
using GamesLauncher.Core.Model;

namespace GamesLauncher.Core.Tests.Filtering;

[TestClass]
public class GameListFilterTests
{
    private static Game Make(string name, string? notes = null, GameStatus status = GameStatus.Ok) => new()
    {
        Id = Guid.NewGuid(),
        DisplayName = name,
        NameKey = name.ToLowerInvariant(),
        FolderPath = name,
        Notes = notes,
        Status = status,
    };

    private static string[] Names(IEnumerable<Game> games) => games.Select(g => g.DisplayName).ToArray();

    [TestMethod]
    public void Apply_FiltersByNameAndNotes()
    {
        Game[] games =
        [
            Make("Alpha Strike"),
            Make("Beta Racer", notes: "a racing game"),
            Make("Gamma Quest", notes: "Plays like ALPHA centauri"),
            Make("Delta Force", notes: null),
        ];

        CollectionAssert.AreEqual(
            new[] { "Alpha Strike", "Gamma Quest" }, Names(GameListFilter.Apply(games, "alpha")),
            "'alpha' should match one name and one note, ignoring case.");
        CollectionAssert.AreEqual(
            new[] { "Beta Racer" }, Names(GameListFilter.Apply(games, "  RACING ")),
            "Surrounding spaces in the filter should be ignored.");
        CollectionAssert.AreEqual(
            Array.Empty<string>(), Names(GameListFilter.Apply(games, "zzz")),
            "A filter matching nothing should give an empty list.");
        Assert.HasCount(4, GameListFilter.Apply(games, null), "A null filter should keep every game.");
        Assert.HasCount(4, GameListFilter.Apply(games, ""), "An empty filter should keep every game.");
        Assert.HasCount(4, GameListFilter.Apply(games, "   "), "A blank filter should keep every game.");
    }

    [TestMethod]
    public void Apply_SortsCultureAware()
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            Game[] games = [Make("Zeta Quest"), Make("Émile's Garden"), Make("beta racer"), Make("Alpha Strike")];

            // Ordinal order would be "Alpha Strike", "Zeta Quest", "beta racer", "Émile's Garden".
            CollectionAssert.AreEqual(
                new[] { "Alpha Strike", "beta racer", "Émile's Garden", "Zeta Quest" },
                Names(GameListFilter.Apply(games, null)));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    public void RowText_StatusSuffixes()
    {
        Assert.AreEqual("Puerto Bravo", GameListFilter.RowText(Make("Puerto Bravo")));
        Assert.AreEqual(
            "Puerto Bravo, please confirm program",
            GameListFilter.RowText(Make("Puerto Bravo", status: GameStatus.NeedsConfirmation)));
        Assert.AreEqual(
            "Puerto Bravo, missing",
            GameListFilter.RowText(Make("Puerto Bravo", status: GameStatus.Missing)));
    }
}
