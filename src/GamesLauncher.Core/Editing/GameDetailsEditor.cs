using GamesLauncher.Core.Model;
using GamesLauncher.Core.Scanning;

namespace GamesLauncher.Core.Editing;

/// <summary>
/// Edit details on a copy of a game: every change goes to <see cref="Draft"/>, and the game itself
/// changes only in <see cref="ApplyTo"/> (the dialog's OK). Never touches any file or folder.
/// Name, website and notes are set on <see cref="Draft"/> directly; the rest through the methods,
/// which keep the stored rules (Entries[0] is the main program; the readme is not among the other
/// documents; a removed older version is never brought back by a rescan).
/// </summary>
public sealed class GameDetailsEditor
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    private bool _folderChanged;

    // The choices as they were before the user changed them (the game as opened, or just after a
    // switch to an older version). Choosing back the same program or readme restores these exactly,
    // so a screen reader user who arrows through a combo box and back changes nothing.
    private LaunchEntry? _baseMain;
    private string? _baseReadme;
    private List<string> _baseOtherDocuments = [];
    private bool _baseConfirmed;
    private bool _mainChanged;
    private bool _readmeChanged;

    public GameDetailsEditor(Game original)
    {
        Draft = Copy(original);
        SetBaseline();
    }

    /// <summary>The edited copy.</summary>
    public Game Draft { get; }

    /// <summary>The main program's path in the game folder, or null when the game has none yet.</summary>
    public string? MainProgram => Draft.Entries.Count > 0 ? Draft.Entries[0].ExeRelativePath : null;

    public bool HasMainProgram => Draft.Entries.Count > 0;

    /// <summary>The found programs (best first), then the current main program if it is not among them.</summary>
    public IReadOnlyList<string> MainProgramChoices
    {
        get
        {
            var choices = Draft.CandidateExes.Distinct(PathComparer).ToList();
            if (MainProgram is { } main && !choices.Contains(main, PathComparer))
            {
                choices.Add(main);
            }

            return choices;
        }
    }

    /// <summary>The readme first (if any), then the other documents.</summary>
    public IReadOnlyList<string> DocumentChoices
    {
        get
        {
            var choices = new List<string>();
            if (Draft.ReadmeRelativePath is { } readme)
            {
                choices.Add(readme);
            }

            choices.AddRange(Draft.OtherDocuments.Where(d => !choices.Contains(d, PathComparer)));
            return choices;
        }
    }

    /// <summary>The other ways to start the game: every entry after the main one.</summary>
    public IReadOnlyList<LaunchEntry> ExtraEntries => Draft.Entries.Skip(1).ToList();

    /// <summary>
    /// Selects the main program (a path in the game folder). A program other than the one the game
    /// had becomes the main entry, without the old program's arguments and working folder, and
    /// confirms the game so rescans keep the choice; with no entries yet, a main entry named after the
    /// game is added. Choosing the program the game had puts its original entry back unchanged and
    /// confirms nothing, so arrowing away and back in the combo box changes nothing.
    /// </summary>
    public void ChooseMainProgram(string relativePath)
    {
        if (_baseMain is not null && PathComparer.Equals(_baseMain.ExeRelativePath, relativePath))
        {
            Draft.Entries[0] = _baseMain;
            _mainChanged = false;
        }
        else if (Draft.Entries.Count == 0)
        {
            Draft.Entries.Add(new LaunchEntry(Draft.DisplayName, relativePath));
            _mainChanged = true;
        }
        else
        {
            Draft.Entries[0] = new LaunchEntry((_baseMain ?? Draft.Entries[0]).Name, relativePath);
            _mainChanged = true;
        }

        UpdateConfirmed();
    }

    /// <summary>
    /// Selects the readme (a path in the game folder); the former readme joins the other documents.
    /// Another document than the game's readme confirms the game; choosing the game's own readme
    /// again puts the documents back as they were and confirms nothing.
    /// </summary>
    public void ChooseReadme(string relativePath)
    {
        if (_baseReadme is not null && PathComparer.Equals(_baseReadme, relativePath))
        {
            Draft.ReadmeRelativePath = _baseReadme;
            Draft.OtherDocuments = _baseOtherDocuments.ToList();
            _readmeChanged = false;
        }
        else
        {
            List<string> all = DocumentChoices.ToList();
            Draft.ReadmeRelativePath = all.FirstOrDefault(d => PathComparer.Equals(d, relativePath)) ?? relativePath;
            Draft.OtherDocuments = all.Where(d => !PathComparer.Equals(d, relativePath)).ToList();
            _readmeChanged = true;
        }

        UpdateConfirmed();
    }

    private void UpdateConfirmed() => Draft.Confirmed = _baseConfirmed || _mainChanged || _readmeChanged;

    /// <summary>Takes the draft's current program, readme and confirmation as the state the user's choices are compared with.</summary>
    private void SetBaseline()
    {
        _baseMain = Draft.Entries.Count > 0 ? Draft.Entries[0] : null;
        _baseReadme = Draft.ReadmeRelativePath;
        _baseOtherDocuments = Draft.OtherDocuments.ToList();
        _baseConfirmed = Draft.Confirmed;
        _mainChanged = false;
        _readmeChanged = false;
    }

    /// <summary>Adds another way to start the game, after the existing ones.</summary>
    /// <exception cref="InvalidOperationException">The game has no main program yet: the new entry would become it.</exception>
    public void AddEntry(LaunchEntry entry)
    {
        if (!HasMainProgram)
        {
            throw new InvalidOperationException("Choose the main program before adding other ways to start.");
        }

        Draft.Entries.Add(entry);
    }

    /// <summary>Renames the extra entry at this index of <see cref="ExtraEntries"/>.</summary>
    public void RenameEntry(int extraIndex, string name) =>
        Draft.Entries[extraIndex + 1] = Draft.Entries[extraIndex + 1] with { Name = name };

    /// <summary>Removes the extra entry at this index of <see cref="ExtraEntries"/>.</summary>
    public void RemoveEntry(int extraIndex) => Draft.Entries.RemoveAt(extraIndex + 1);

    /// <summary>
    /// Switches the game to an older version's folder, whose found programs (best first) and documents
    /// the caller read from it. The current folder becomes an older version, so the user can switch
    /// back; the program and readme follow the same rules as a rescan finding a new version.
    /// </summary>
    public void UseOlderVersion(OlderVersion older, IReadOnlyList<string> candidateExes, IReadOnlyList<string> documents)
    {
        LibraryMerger.SwitchToFolder(Draft, older.FolderPath, older.Version, candidateExes, documents, keepCurrentAsOlder: true);
        _folderChanged = true;

        // The program and readme are now the new folder's; later choices are compared with these.
        SetBaseline();
    }

    /// <summary>
    /// Takes an older version off the list and remembers its folder as dismissed, so rescans do not
    /// bring it back. Nothing on disk is touched. The game's current folder is never dismissed.
    /// </summary>
    public void RemoveOlderVersion(OlderVersion older)
    {
        Draft.OlderVersions.RemoveAll(o => PathComparer.Equals(o.FolderPath, older.FolderPath));
        bool isCurrent = PathComparer.Equals(older.FolderPath, Draft.FolderPath);
        if (!isCurrent && !Draft.DismissedFolders.Contains(older.FolderPath, PathComparer))
        {
            Draft.DismissedFolders.Add(older.FolderPath);
        }
    }

    /// <summary>
    /// The dialog's OK: copies the edits to <paramref name="target"/> (its id, name key and last-played
    /// time stay) and updates its status. After a folder switch the new folder is checked; otherwise a
    /// missing game stays missing, and any other game is Ok or still to be confirmed.
    /// </summary>
    public void ApplyTo(Game target, string? gamesRoot, Func<string, bool> folderExists)
    {
        Game copy = Copy(Draft);
        target.DisplayName = copy.DisplayName;
        target.FolderPath = copy.FolderPath;
        target.Entries = copy.Entries;
        target.CandidateExes = copy.CandidateExes;
        target.ReadmeRelativePath = copy.ReadmeRelativePath;
        target.OtherDocuments = copy.OtherDocuments;
        target.Website = copy.Website;
        target.Notes = copy.Notes;
        target.DetectedVersion = copy.DetectedVersion;
        target.Confirmed = copy.Confirmed;
        target.OlderVersions = copy.OlderVersions;
        target.DismissedFolders = copy.DismissedFolders;

        if (_folderChanged)
        {
            target.Status = GameFolders.Exists(target.FolderPath, gamesRoot, folderExists)
                ? LibraryMerger.StatusFor(target)
                : GameStatus.Missing;
        }
        else if (target.Status != GameStatus.Missing)
        {
            target.Status = LibraryMerger.StatusFor(target);
        }
    }

    private static Game Copy(Game game) => new()
    {
        Id = game.Id,
        DisplayName = game.DisplayName,
        NameKey = game.NameKey,
        FolderPath = game.FolderPath,
        AddedByHand = game.AddedByHand,
        Entries = game.Entries.ToList(),
        CandidateExes = game.CandidateExes.ToList(),
        ReadmeRelativePath = game.ReadmeRelativePath,
        OtherDocuments = game.OtherDocuments.ToList(),
        Website = game.Website,
        Notes = game.Notes,
        DetectedVersion = game.DetectedVersion,
        Confirmed = game.Confirmed,
        Status = game.Status,
        LastPlayed = game.LastPlayed,
        OlderVersions = game.OlderVersions.ToList(),
        DismissedFolders = game.DismissedFolders.ToList(),
    };
}
