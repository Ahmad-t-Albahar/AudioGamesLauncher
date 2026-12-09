using System.Globalization;
using GamesLauncher.App.Dialogs;
using GamesLauncher.Core.Detection;
using GamesLauncher.Core.Filtering;
using GamesLauncher.Core.Launching;
using GamesLauncher.Core.Model;
using GamesLauncher.Core.Scanning;

namespace GamesLauncher.App;

internal sealed partial class MainForm
{
    /// <summary>Settings > Launcher settings.</summary>
    private void OpenSettings()
    {
        using (var dialog = new SettingsDialog(_settings))
        {
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _settings = dialog.Result;
                try
                {
                    _store.SaveSettings(_settings);
                    _announcer.Status(Strings.SettingsSaved);
                }
                catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
                {
                    _announcer.Error(Strings.SettingsNotSaved);
                }
            }
        }

        FocusSelectedGame();
    }

    /// <summary>
    /// F2 or Game > Edit details. The dialog edits a copy and applies it to the game only on OK; the
    /// list then shows the new row text with the same game selected, and the library is saved.
    /// Not while a scan runs: its result would be merged into the game while the dialog is open.
    /// </summary>
    private void EditSelected()
    {
        if (RequireGame() is not { } game)
        {
            return; // A placeholder row: nothing to edit; RequireGame said so.
        }

        if (_scanCts is not null)
        {
            FocusSelectedGame();
            _announcer.Info(Strings.WaitForScan);
            return;
        }

        bool applied;
        using (var dialog = new EditDetailsDialog(game, _library.GamesRoot, _announcer))
        {
            applied = dialog.ShowDialog(this) == DialogResult.OK;
        }

        if (applied)
        {
            _libraryChanged = true;
            RefillList(); // New name or status; the same game stays selected.
        }

        FocusSelectedGame();
        if (!applied)
        {
            return;
        }

        if (TrySaveLibrary())
        {
            _announcer.Status(Strings.DetailsSaved);
        }
        else
        {
            _announcer.Error(Strings.LibraryNotSaved);
        }
    }

    /// <summary>
    /// Delete or Game > Remove from list: after a Yes/No confirmation naming the game, takes it off the
    /// list (never touching its folder or files) and saves. Focus moves to the next game, or to the
    /// previous one when it was the last. Not while a scan runs: its result is merged into the list.
    /// </summary>
    private void RemoveSelected()
    {
        if (RequireGame() is not { } game)
        {
            return;
        }

        if (_scanCts is not null)
        {
            FocusSelectedGame();
            _announcer.Info(Strings.WaitForScan);
            return;
        }

        DialogResult answer = MessageBox.Show(
            this,
            Format(Strings.RemoveGameQuestion, game.DisplayName),
            Strings.RemoveGameTitle,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes || !_library.Games.Contains(game))
        {
            FocusSelectedGame();
            return;
        }

        RemoveGames([game]);
        if (TrySaveLibrary())
        {
            // The next game, now focused, is read anyway; a spoken message would talk over it.
            _announcer.Status(Format(Strings.GameRemoved, game.DisplayName));
        }
        else
        {
            _announcer.Error(Strings.LibraryNotSaved);
        }
    }

    /// <summary>
    /// Library > Remove missing games: after a Yes/No confirmation naming them, takes every game whose
    /// folder the last scan did not find off the list, and saves. Their folders are not touched.
    /// </summary>
    private void RemoveMissingGames()
    {
        if (_scanCts is not null)
        {
            FocusSelectedGame();
            _announcer.Info(Strings.WaitForScan);
            return;
        }

        List<Game> missing = _library.Games
            .Where(g => g.Status == GameStatus.Missing)
            .OrderBy(g => g.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (missing.Count == 0)
        {
            FocusSelectedGame();
            _announcer.Info(Strings.NoMissingGames);
            return;
        }

        string question = missing.Count == 1
            ? Format(Strings.RemoveOneMissingQuestion, missing[0].DisplayName)
            : string.Format(
                CultureInfo.CurrentCulture, Strings.RemoveMissingQuestion, missing.Count, string.Join(", ", missing.Select(g => g.DisplayName)));
        DialogResult answer = MessageBox.Show(
            this, question, Strings.RemoveMissingTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            FocusSelectedGame();
            return;
        }

        RemoveGames(missing);
        if (TrySaveLibrary())
        {
            _announcer.Info(missing.Count == 1
                ? Strings.OneMissingRemoved
                : string.Format(CultureInfo.CurrentCulture, Strings.MissingRemoved, missing.Count));
        }
        else
        {
            _announcer.Error(Strings.LibraryNotSaved);
        }
    }

    /// <summary>
    /// Takes these games off the list and refills it. When the selected game is one of them, the next
    /// row still shown is selected, or, at the end, the previous one; focus is back on the list.
    /// </summary>
    private void RemoveGames(IReadOnlyCollection<Game> removed)
    {
        Guid? select = null;
        int index = _gamesList.SelectedIndex;
        if (index >= 0 && _gamesList.Items[index] is GameRow { Game: { } selected } && removed.Contains(selected))
        {
            select = NeighbourRow(index, +1, removed) ?? NeighbourRow(index, -1, removed);
        }

        foreach (Game game in removed)
        {
            _library.Games.Remove(game);
        }

        _libraryChanged = true;
        RefillList(select);
        FocusSelectedGame();
    }

    /// <summary>The first game after (step +1) or before (step -1) this row that is not being removed, or null.</summary>
    private Guid? NeighbourRow(int index, int step, IReadOnlyCollection<Game> removed)
    {
        for (int i = index + step; i >= 0 && i < _gamesList.Items.Count; i += step)
        {
            if (_gamesList.Items[i] is GameRow { Game: { } game } && !removed.Contains(game))
            {
                return game.Id;
            }
        }

        return null;
    }

    /// <summary>Help > Keyboard shortcuts.</summary>
    private void ShowShortcuts()
    {
        using (var dialog = new ShortcutsDialog())
        {
            dialog.ShowDialog(this);
        }

        FocusSelectedGame();
    }

    /// <summary>
    /// Ctrl+M: speaks the last message again. Focus stays in the filter box when it is there;
    /// otherwise it goes back to the selected game.
    /// </summary>
    private void RepeatLastMessage()
    {
        if (!_filterBox.Focused)
        {
            FocusSelectedGame();
        }

        _announcer.Repeat();
    }

    /// <summary>Help > About.</summary>
    private void ShowAbout()
    {
        string version = typeof(MainForm).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        MessageBox.Show(this, Format(Strings.AboutText, version), Strings.AboutTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
        FocusSelectedGame();
    }

    /// <summary>
    /// Library > Skipped folders. Lists the folders the last scan skipped; when it skipped none (or
    /// there was no scan yet), the games folder is scanned first, saying so once, and the dialog
    /// opens when the scan is done. Not while another scan runs.
    /// </summary>
    private void OpenSkippedFolders()
    {
        if (_scanCts is not null)
        {
            FocusSelectedGame();
            _announcer.Info(Strings.WaitForScan);
            return;
        }

        if (string.IsNullOrEmpty(_library.GamesRoot))
        {
            FocusSelectedGame();
            _announcer.Info(Strings.NoGamesFolder);
            return;
        }

        if (_lastSkipped is null || _lastSkipped.Count == 0)
        {
            FocusSelectedGame(); // The list keeps focus while the scan runs.
            _announcer.Info(Strings.Scanning);
            StartScan(atStartup: false, afterScan: ShowSkippedFolders);
            return;
        }

        ShowSkippedFolders();
    }

    /// <summary>
    /// Shows the skipped folders that are not in the list yet. "Add anyway" closes the dialog with a
    /// program in one of them; that folder is then added as a game (queued, after the dialog is gone).
    /// </summary>
    private void ShowSkippedFolders()
    {
        if (_scanCts is not null)
        {
            // A rescan (F5) started after this was queued; its result would change the folders.
            FocusSelectedGame();
            _announcer.Info(Strings.WaitForScan);
            return;
        }

        if (AnotherWindowIsOpen())
        {
            // Queued after a scan, while the user opened another dialog (for example Settings): never
            // open over it. The main window is disabled while a modal dialog or message box is open.
            _announcer.Info(Strings.SkippedNotOpenedOtherWindow);
            return;
        }

        IReadOnlyList<SkippedFolder> lastSkipped = _lastSkipped ?? [];
        IReadOnlyList<SkippedFolder> notInList = LibraryMerger.SkippedNotInLibrary(_library, lastSkipped);
        (string Folder, string Program)? chosen;
        using (var dialog = new SkippedFoldersDialog(
            notInList, allAdded: lastSkipped.Count > 0 && notInList.Count == 0, _library.GamesRoot, _announcer))
        {
            dialog.ShowDialog(this);
            chosen = dialog.Chosen;
        }

        FocusSelectedGame();
        if (chosen is { } choice)
        {
            BeginInvoke(() => AddGame(choice.Folder, choice.Program));
        }
    }

    /// <summary>True while a dialog, message box or any other window of the app is open over the main window.</summary>
    /// <remarks>
    /// A modal dialog or message box disables its owner with the native EnableWindow, which the
    /// WinForms Enabled property does not reflect, so the window's native state is read instead.
    /// The form lists cover the app's own dialogs; the native state also covers message boxes and
    /// the standard Open dialog, which are not forms.
    /// </remarks>
    private bool AnotherWindowIsOpen() =>
        (IsHandleCreated && !IsWindowEnabled(Handle))
        || OwnedForms.Any(f => f.Visible)
        || Application.OpenForms.Cast<Form>().Any(f => !ReferenceEquals(f, this) && f.Visible);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr hwnd);

    /// <summary>
    /// Library > Add a game by hand: asks for a game's program anywhere; its folder becomes the game's
    /// folder. The game is added (queued, after the Open dialog is gone) and Edit details opens next.
    /// </summary>
    private void AddGameByHand()
    {
        if (_scanCts is not null)
        {
            FocusSelectedGame();
            _announcer.Info(Strings.WaitForScan);
            return;
        }

        string? program = GameFilePicker.ChooseProgram(this, _library.GamesRoot, Strings.ChooseGameProgramTitle);
        FocusSelectedGame();
        if (program is null)
        {
            return;
        }

        if (!GameFilePicker.IsProgram(program) || Path.GetDirectoryName(program) is not { } folder)
        {
            _announcer.Error(Strings.NotAProgram);
            return;
        }

        BeginInvoke(() => AddGame(folder, program));
    }

    /// <summary>
    /// Adds a game the user chose by hand (<see cref="HandAddedGames"/>): confirmed, with the chosen
    /// program. A folder that is already a game in the list is not added twice: that game is selected
    /// and the user is told. Otherwise the new game is selected, the list is saved, and Edit details
    /// opens for it; Cancel there keeps the game.
    /// </summary>
    private void AddGame(string folder, string program)
    {
        if (_scanCts is not null)
        {
            FocusSelectedGame();
            _announcer.Info(Strings.WaitForScan);
            return;
        }

        if (HandAddedGames.FindByFolder(_library, folder) is { } existing)
        {
            SelectGame(existing);
            FocusSelectedGame();
            _announcer.Info(Format(Strings.GameAlreadyInList, existing.DisplayName));
            return;
        }

        IReadOnlyList<string> documents;
        try
        {
            documents = DocumentDetector.Detect(folder, CultureInfo.CurrentUICulture);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or System.Security.SecurityException)
        {
            documents = []; // The readme can be chosen in Edit details.
        }

        Game game = HandAddedGames.Create(folder, program, _library.GamesRoot, documents);
        _library.Games.Add(game);
        _libraryChanged = true;
        SelectGame(game);
        FocusSelectedGame();
        if (!TrySaveLibrary())
        {
            _announcer.Error(Strings.LibraryNotSaved);
            return;
        }

        _announcer.Status(Format(Strings.GameAdded, game.DisplayName));
        BeginInvoke(EditSelected);
    }

    /// <summary>Selects this game in the list, clearing the filter first if it hides the game.</summary>
    private void SelectGame(Game game)
    {
        if (!GameListFilter.Apply(_library.Games, _filterBox.Text).Contains(game))
        {
            _filterBox.Clear(); // Refills the list (OnFilterChanged).
        }

        RefillList(select: game.Id);
    }
}
