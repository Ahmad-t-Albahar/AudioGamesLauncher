using GamesLauncher.Core.Editing;
using GamesLauncher.Core.Model;
using GamesLauncher.Core.Naming;

namespace GamesLauncher.Core.Scanning;

/// <summary>
/// Games the user adds by choosing a program (Library > Add a game by hand, or "Add anyway" on a
/// skipped folder). Such a game is confirmed at once, so rescans keep the user's program. Its folder
/// is stored relative to the games folder when it is inside it, otherwise as a full path (in long
/// names). Paths are compared through <see cref="FolderPaths"/>, so a short (8.3) games folder and the
/// Open dialog's long paths still match. Nothing here changes any file or folder.
/// </summary>
public static class HandAddedGames
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// A new hand-added game for the program <paramref name="exePath"/> in <paramref name="gameFolder"/>
    /// (both full paths). The name and version come from the folder's name (from the program's name
    /// when the folder is a drive). <paramref name="documents"/> are the folder's documents, readme
    /// first, as <see cref="Detection.DocumentDetector"/> finds them.
    /// </summary>
    /// <exception cref="ArgumentException">The program is not inside the game folder.</exception>
    public static Game Create(string gameFolder, string exePath, string? gamesRoot, IReadOnlyList<string> documents)
    {
        string folder = Normalize(gameFolder);
        if (!DetailsRules.TryMakeRelative(folder, Normalize(exePath), out string? exeRelative))
        {
            throw new ArgumentException("The program must be inside the game folder.", nameof(exePath));
        }

        ParsedName name = GameNameParser.Parse(Path.GetFileName(folder));
        if (name.DisplayName.Length == 0)
        {
            name = GameNameParser.Parse(Path.GetFileNameWithoutExtension(exePath));
        }

        return new Game
        {
            Id = Guid.NewGuid(),
            DisplayName = name.DisplayName,
            NameKey = name.NameKey,
            DetectedVersion = name.Version,
            FolderPath = StoredFolderPath(folder, gamesRoot),
            AddedByHand = true,
            Confirmed = true,
            Status = GameStatus.Ok,
            Entries = [new LaunchEntry(name.DisplayName, exeRelative!)],
            CandidateExes = [exeRelative!],
            ReadmeRelativePath = documents.FirstOrDefault(),
            OtherDocuments = documents.Skip(1).ToList(),
        };
    }

    /// <summary>The game in the list whose folder is this one (a full path), or null.</summary>
    public static Game? FindByFolder(Library library, string gameFolder)
    {
        string wanted = Normalize(gameFolder);
        return library.Games.FirstOrDefault(
            g => GameFolders.Resolve(g.FolderPath, library.GamesRoot) is { } full && PathComparer.Equals(Normalize(full), wanted));
    }

    /// <summary>
    /// The folder as stored: relative to the games folder when it is inside it (and is not the games
    /// folder itself), otherwise the full path.
    /// </summary>
    private static string StoredFolderPath(string folder, string? gamesRoot)
    {
        if (string.IsNullOrEmpty(gamesRoot) || !DetailsRules.TryMakeRelative(Normalize(gamesRoot), folder, out string? relative))
        {
            return folder;
        }

        return relative!;
    }

    private static string Normalize(string path) => FolderPaths.Canonical(path);
}
