namespace GamesLauncher.Core.Model;

public enum GameStatus { Ok, NeedsConfirmation, Missing }

public sealed record LaunchEntry(string Name, string ExeRelativePath, string? Arguments = null, string? WorkingFolderOverride = null);

public sealed record OlderVersion(string FolderPath, string? Version);

public sealed class Game
{
    public Guid Id { get; set; }
    public string DisplayName { get; set; } = "";
    public string NameKey { get; set; } = "";

    /// <summary>Relative to <see cref="Library.GamesRoot"/> unless rooted.</summary>
    public string FolderPath { get; set; } = "";

    public bool AddedByHand { get; set; }

    /// <summary>Entries[0] is the main launch entry.</summary>
    public List<LaunchEntry> Entries { get; set; } = [];

    public List<string> CandidateExes { get; set; } = [];
    public string? ReadmeRelativePath { get; set; }
    public List<string> OtherDocuments { get; set; } = [];
    public string? Website { get; set; }
    public string? Notes { get; set; }
    public string? DetectedVersion { get; set; }
    public bool Confirmed { get; set; }
    public GameStatus Status { get; set; }
    public DateTimeOffset? LastPlayed { get; set; }
    public List<OlderVersion> OlderVersions { get; set; } = [];

    /// <summary>Folders (same form as <see cref="FolderPath"/>) the user removed; rescans never bring them back.</summary>
    public List<string> DismissedFolders { get; set; } = [];

    /// <summary>
    /// True when the main program is only the launcher's guess and the user should confirm it: not
    /// confirmed, and either several programs were found or there is no main entry. A scanned game with
    /// one program is not confirmed either, but needs nothing from the user. This is the
    /// "please confirm program" test, whether or not the folder is missing now.
    /// </summary>
    public bool NeedsProgramConfirmation => !Confirmed && (CandidateExes.Count > 1 || Entries.Count == 0);

    /// <summary>The game's folder as a full path, or null when it cannot be found (see <see cref="GameFolders.Resolve"/>).</summary>
    public string? ResolveFolder(string? gamesRoot) => GameFolders.Resolve(FolderPath, gamesRoot);
}

/// <summary>Turns a stored game folder (relative to the games folder unless rooted) into a full path.</summary>
public static class GameFolders
{
    /// <summary>
    /// A rooted folder is returned as it is; a relative one is combined with the games folder. With
    /// no games folder a relative folder cannot be found, so the result is null and callers treat
    /// the game as missing. It is never resolved against the working directory.
    /// </summary>
    public static string? Resolve(string folderPath, string? gamesRoot)
    {
        if (Path.IsPathRooted(folderPath))
        {
            return folderPath;
        }

        return string.IsNullOrEmpty(gamesRoot) ? null : Path.Combine(gamesRoot, folderPath);
    }

    /// <summary>True when the folder resolves and the check says it exists.</summary>
    public static bool Exists(string folderPath, string? gamesRoot, Func<string, bool> folderExists) =>
        Resolve(folderPath, gamesRoot) is { } full && folderExists(full);
}

public sealed class Library
{
    public int SchemaVersion { get; set; } = 1;
    public string? GamesRoot { get; set; }
    public List<Game> Games { get; set; } = [];
}

public sealed class Settings
{
    public bool ScanOnOpen { get; set; } = true;
    public bool MinimizeAfterLaunch { get; set; }
}

public sealed record LoadResult<T>(T Value, string? Problem);
