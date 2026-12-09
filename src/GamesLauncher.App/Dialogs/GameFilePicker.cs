using GamesLauncher.Core.Editing;
using GamesLauncher.Core.Scanning;

namespace GamesLauncher.App.Dialogs;

/// <summary>
/// The standard Open dialog for choosing a game's files. The Browse buttons of Edit details start in
/// the game's folder and accept only a file inside it (stored relative to it, as entries and documents
/// are); adding a game by hand asks for a program anywhere. Nothing is opened, started or changed; the
/// dialog only returns a path.
/// </summary>
internal static class GameFilePicker
{
    /// <summary>
    /// Asks for a file in the game's folder. Returns its path relative to the folder, or null when the
    /// user cancelled or the choice was refused. A refusal gives its one plain error in
    /// <paramref name="problem"/> (null after a cancel); the caller shows it with <see cref="FieldError"/>,
    /// so focus moves first and the error is said last, the same as every other field error.
    /// </summary>
    /// <param name="gameFolder">The game's folder as a full path, or null when it cannot be found.</param>
    /// <param name="programOnly">True to accept only .exe files.</param>
    public static string? Choose(
        IWin32Window owner, string? gameFolder, string filter, string title, bool programOnly, out string? problem)
    {
        problem = null;
        if (gameFolder is null || !Directory.Exists(gameFolder))
        {
            problem = Strings.GameFolderNotFound;
            return null;
        }

        string chosen;
        using (var dialog = new OpenFileDialog
        {
            Filter = filter,
            Title = title,
            InitialDirectory = gameFolder,
            RestoreDirectory = true,
            CheckFileExists = true,
        })
        {
            if (dialog.ShowDialog(owner) != DialogResult.OK || string.IsNullOrEmpty(dialog.FileName))
            {
                return null;
            }

            chosen = dialog.FileName;
        }

        // Core cannot start a program or open a document outside the game's folder on purpose, so such
        // a choice is refused rather than stored as a full path. Both paths are made canonical first,
        // so a short (8.3) name, a different case or a junction on one side does not refuse a file
        // that is really inside the folder.
        if (!DetailsRules.TryMakeRelative(FolderPaths.Canonical(gameFolder), FolderPaths.Canonical(chosen), out string? relative))
        {
            problem = Strings.NotInGameFolder;
            return null;
        }

        if (programOnly && !IsProgram(relative!))
        {
            problem = Strings.NotAProgram;
            return null;
        }

        return relative;
    }

    /// <summary>
    /// Asks for a program anywhere (Add a game by hand, Add anyway), starting in
    /// <paramref name="initialFolder"/> when it exists. Returns the chosen file's full path, or null
    /// when the user cancelled. The caller checks where it is and that it is a program.
    /// </summary>
    public static string? ChooseProgram(IWin32Window owner, string? initialFolder, string title)
    {
        using var dialog = new OpenFileDialog
        {
            Filter = Strings.ProgramFileFilter,
            Title = title,
            RestoreDirectory = true,
            CheckFileExists = true,
        };
        if (initialFolder is not null && Directory.Exists(initialFolder))
        {
            dialog.InitialDirectory = initialFolder;
        }

        return dialog.ShowDialog(owner) == DialogResult.OK && !string.IsNullOrEmpty(dialog.FileName)
            ? dialog.FileName
            : null;
    }

    /// <summary>True when the path names a program (its name ends in .exe).</summary>
    public static bool IsProgram(string path) =>
        string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase);
}
