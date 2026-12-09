using GamesLauncher.Core.Model;

namespace GamesLauncher.Core.Scanning;

public sealed record MergeSummary(int Total, int Added, int NeedConfirming, int Missing, int NewVersions, int Skipped);

/// <summary>
/// Merges a folder scan into the saved library, in place. Never touches game folders:
/// the only file system access is <c>folderExists</c> and reading folder last-write times.
/// </summary>
public static class LibraryMerger
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    public static MergeSummary Merge(Library library, ScanResult scan, Func<string, bool> folderExists)
    {
        int added = 0;
        int newVersions = 0;

        // Each hand-added game's folder is made canonical once per merge (FolderPaths.Canonical asks
        // Windows for its long name), not once per scanned folder. The merge adds no hand-added games.
        List<string> handAddedFolders = library.Games
            .Where(g => g.AddedByHand)
            .Select(g => GameFolders.Resolve(g.FolderPath, library.GamesRoot))
            .OfType<string>()
            .Select(FolderPaths.Canonical)
            .ToList();

        foreach (var detected in scan.Games)
        {
            string folder = detected.FolderName;

            if (library.Games.Any(g => g.DismissedFolders.Contains(folder, PathComparer)))
            {
                continue;
            }

            var sameFolder = library.Games.FirstOrDefault(g => PathComparer.Equals(g.FolderPath, folder));
            if (sameFolder is not null)
            {
                Refresh(sameFolder, detected);
                continue;
            }

            if (library.Games.Any(g => g.OlderVersions.Any(o => PathComparer.Equals(o.FolderPath, folder))))
            {
                continue;
            }

            // A game the user added by hand from inside this folder (or this folder by its full path)
            // already stands for it: adding the folder as well would list the game twice. Trade-off:
            // a game added by hand from deep inside a folder that was never scanned (Foo\bin before
            // Foo was a game) keeps Foo from ever being added by a scan; the user's choice wins.
            if (handAddedFolders.Count > 0 && Holds(folder, handAddedFolders, library.GamesRoot))
            {
                continue;
            }

            var sameName = library.Games
                .Where(g => !g.AddedByHand && g.NameKey == detected.Name.NameKey)
                .OrderBy(g => g.Status == GameStatus.Missing)
                .FirstOrDefault();
            if (sameName is not null)
            {
                if (IsNewer(detected, sameName.DetectedVersion, sameName.ResolveFolder(library.GamesRoot), library.GamesRoot))
                {
                    SwitchToFolder(sameName, detected, keepCurrentAsOlder: true);
                    newVersions++;
                }
                else
                {
                    sameName.OlderVersions.Add(new OlderVersion(folder, detected.Name.Version));
                }

                continue;
            }

            library.Games.Add(NewGame(detected));
            added++;
        }

        foreach (var game in library.Games)
        {
            if (game.Confirmed && game.Entries.Count == 0)
            {
                game.Confirmed = false;
            }

            game.OlderVersions.RemoveAll(o => !GameFolders.Exists(o.FolderPath, library.GamesRoot, folderExists));
            if (!GameFolders.Exists(game.FolderPath, library.GamesRoot, folderExists))
            {
                FallBackToNewestOlderVersion(game, scan, library.GamesRoot);
            }

            game.Status = GameFolders.Exists(game.FolderPath, library.GamesRoot, folderExists) ? StatusFor(game) : GameStatus.Missing;
        }

        return new MergeSummary(
            Total: library.Games.Count,
            Added: added,
            NeedConfirming: library.Games.Count(g => g.Status == GameStatus.NeedsConfirmation),
            Missing: library.Games.Count(g => g.Status == GameStatus.Missing),
            NewVersions: newVersions,
            Skipped: SkippedNotInLibrary(library, scan.Skipped).Count);
    }

    /// <summary>
    /// The skipped folders that are not in the list. A folder that is a game's folder (for example one
    /// the user added with "Add anyway"), or that holds one (a game added by hand from a folder inside
    /// it), is in the list, so it no longer counts as skipped and is not offered again.
    /// </summary>
    public static IReadOnlyList<SkippedFolder> SkippedNotInLibrary(Library library, IReadOnlyList<SkippedFolder> skipped)
    {
        if (skipped.Count == 0)
        {
            return [];
        }

        // Each game's folder is read once (FolderPaths.Canonical asks Windows for its long name).
        List<string> gameFolders = library.Games
            .Select(g => GameFolders.Resolve(g.FolderPath, library.GamesRoot))
            .OfType<string>()
            .Select(FolderPaths.Canonical)
            .ToList();
        return skipped.Where(s => !IsInLibrary(s)).ToList();

        bool IsInLibrary(SkippedFolder skippedFolder)
        {
            if (GameFolders.Resolve(skippedFolder.FolderName, library.GamesRoot) is not { } resolved)
            {
                return false;
            }

            string folder = FolderPaths.Canonical(resolved);
            return gameFolders.Any(g => FolderPaths.IsSameOrInsideCanonical(g, folder));
        }
    }

    /// <summary>
    /// True when one of the (canonical) game folders is the scanned folder <paramref name="folder"/>
    /// (a name in the games folder) or lies inside it, whether the game stores it relative or as a full path.
    /// </summary>
    private static bool Holds(string folder, List<string> canonicalGameFolders, string? gamesRoot)
    {
        if (GameFolders.Resolve(folder, gamesRoot) is not { } scanned)
        {
            return false;
        }

        string canonical = FolderPaths.Canonical(scanned);
        return canonicalGameFolders.Any(g => FolderPaths.IsSameOrInsideCanonical(g, canonical));
    }

    /// <summary>The status of a game whose folder exists: confirmed, or still to be confirmed.</summary>
    internal static GameStatus StatusFor(Game game) =>
        game.NeedsProgramConfirmation ? GameStatus.NeedsConfirmation : GameStatus.Ok;

    private static Game NewGame(DetectedGame detected)
    {
        var game = new Game
        {
            Id = Guid.NewGuid(),
            DisplayName = detected.Name.DisplayName,
            NameKey = detected.Name.NameKey,
            FolderPath = detected.FolderName,
        };
        Refresh(game, detected);
        return game;
    }

    /// <summary>Rule 1: the game's own folder was scanned again.</summary>
    private static void Refresh(Game game, DetectedGame detected)
    {
        game.CandidateExes = detected.Exes.Ranked.Select(c => c.RelativePath).ToList();
        game.DetectedVersion = detected.Name.Version;

        if (game.Confirmed && game.Entries.Count == 0)
        {
            game.Confirmed = false;
        }

        if (!game.Confirmed)
        {
            ResetMainEntry(game);
            game.ReadmeRelativePath = detected.Documents.FirstOrDefault();
        }

        game.OtherDocuments = OtherDocuments(detected, game.ReadmeRelativePath);
    }

    /// <summary>
    /// When the game's folder is gone, moves it to its newest older version that still exists and was scanned,
    /// instead of marking it missing.
    /// </summary>
    private static void FallBackToNewestOlderVersion(Game game, ScanResult scan, string? gamesRoot)
    {
        DetectedGame? newest = null;
        foreach (var older in game.OlderVersions)
        {
            var detected = scan.Games.FirstOrDefault(d => PathComparer.Equals(d.FolderName, older.FolderPath));
            if (detected is not null && (newest is null || IsNewer(detected, newest.Name.Version, GameFolders.Resolve(newest.FolderName, gamesRoot), gamesRoot)))
            {
                newest = detected;
            }
        }

        if (newest is not null)
        {
            SwitchToFolder(game, newest, keepCurrentAsOlder: false);
        }
    }

    /// <summary>
    /// Moves the game to another version's folder: keeps the user's data and re-detects the main entry.
    /// The new folder leaves <see cref="Game.OlderVersions"/>; the current one joins it when <paramref name="keepCurrentAsOlder"/>.
    /// </summary>
    private static void SwitchToFolder(Game game, DetectedGame detected, bool keepCurrentAsOlder) =>
        SwitchToFolder(
            game, detected.FolderName, detected.Name.Version,
            detected.Exes.Ranked.Select(c => c.RelativePath).ToList(), detected.Documents, keepCurrentAsOlder);

    /// <summary>
    /// Moves the game to the version in <paramref name="folder"/>, whose found programs (best first) and
    /// documents are given. The confirmed program is kept when the folder has it (same path, else same
    /// file name); otherwise the best guess becomes the main entry, to be confirmed. The readme is kept
    /// when the folder has it, else the first document is used. Extra entries, notes and website stay.
    /// Also used by Edit details' "Use this version".
    /// </summary>
    internal static void SwitchToFolder(
        Game game, string folder, string? version, IReadOnlyList<string> candidateExes,
        IReadOnlyList<string> documents, bool keepCurrentAsOlder)
    {
        if (keepCurrentAsOlder && !game.OlderVersions.Any(o => PathComparer.Equals(o.FolderPath, game.FolderPath)))
        {
            game.OlderVersions.Add(new OlderVersion(game.FolderPath, game.DetectedVersion));
        }

        game.OlderVersions.RemoveAll(o => PathComparer.Equals(o.FolderPath, folder));
        game.FolderPath = folder;
        game.CandidateExes = candidateExes.ToList();
        game.DetectedVersion = version;

        string? match = null;
        if (game.Confirmed && game.Entries.Count > 0)
        {
            string confirmedExe = game.Entries[0].ExeRelativePath;
            match = game.CandidateExes.FirstOrDefault(c => PathComparer.Equals(c, confirmedExe))
                ?? game.CandidateExes.FirstOrDefault(c => PathComparer.Equals(Path.GetFileName(c), Path.GetFileName(confirmedExe)));
        }

        if (match is not null)
        {
            game.Entries[0] = game.Entries[0] with { ExeRelativePath = match };
        }
        else
        {
            game.Confirmed = false;
            ResetMainEntry(game);
        }

        string? readme = game.ReadmeRelativePath;
        game.ReadmeRelativePath = readme is not null && documents.Contains(readme, PathComparer)
            ? documents.First(d => PathComparer.Equals(d, readme))
            : documents.FirstOrDefault();
        game.OtherDocuments = OtherDocuments(documents, game.ReadmeRelativePath);
    }

    /// <summary>Points Entries[0] at the top-ranked candidate, keeping any extra entries the user added.</summary>
    private static void ResetMainEntry(Game game)
    {
        if (game.CandidateExes.Count == 0)
        {
            return;
        }

        var main = new LaunchEntry(game.DisplayName, game.CandidateExes[0]);
        if (game.Entries.Count == 0)
        {
            game.Entries.Add(main);
        }
        else
        {
            game.Entries[0] = main;
        }
    }

    private static List<string> OtherDocuments(DetectedGame detected, string? readme) =>
        OtherDocuments(detected.Documents, readme);

    private static List<string> OtherDocuments(IReadOnlyList<string> documents, string? readme) =>
        documents.Where(d => !PathComparer.Equals(d, readme)).ToList();

    /// <summary>
    /// True when the scanned folder is a newer version than the one at <paramref name="currentAbsolutePath"/>.
    /// A current folder that cannot be resolved (null) counts as older; a scanned one that cannot, as not newer.
    /// </summary>
    private static bool IsNewer(DetectedGame detected, string? currentVersion, string? currentAbsolutePath, string? gamesRoot)
    {
        int? byVersion = CompareVersions(detected.Name.Version, currentVersion);
        if (byVersion is int result)
        {
            return result > 0;
        }

        if (GameFolders.Resolve(detected.FolderName, gamesRoot) is not { } scannedPath)
        {
            return false;
        }

        if (currentAbsolutePath is null)
        {
            return true;
        }

        var scannedTime = Directory.GetLastWriteTimeUtc(scannedPath);
        var currentTime = Directory.GetLastWriteTimeUtc(currentAbsolutePath);
        return scannedTime > currentTime;
    }

    /// <summary>Compares numeric parts split on '.' and '-'; missing parts count as 0. Null when either can't be compared.</summary>
    private static int? CompareVersions(string? a, string? b)
    {
        var left = NumericParts(a);
        var right = NumericParts(b);
        if (left is null || right is null)
        {
            return null;
        }

        for (int i = 0; i < Math.Max(left.Count, right.Count); i++)
        {
            long l = i < left.Count ? left[i] : 0;
            long r = i < right.Count ? right[i] : 0;
            if (l != r)
            {
                return l.CompareTo(r);
            }
        }

        return 0;
    }

    private static List<long>? NumericParts(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        var parts = new List<long>();
        foreach (string part in version.Split('.', '-'))
        {
            if (!long.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long value))
            {
                return null;
            }

            parts.Add(value);
        }

        return parts;
    }
}
