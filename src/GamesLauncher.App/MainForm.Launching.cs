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
    /// <summary>The game's documents other than its readme, each once, in the order found.</summary>
    private static IEnumerable<string> OtherDocuments(Game game) =>
        game.OtherDocuments
            .Where(d => !string.IsNullOrEmpty(d)
                && !string.Equals(d, game.ReadmeRelativePath, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Game > Other ways to start, for a game that has none (or on the placeholder row).</summary>
    private void AnnounceNoOtherWays()
    {
        if (RequireGame() is not null)
        {
            FocusSelectedGame();
            _announcer.Info(Strings.NoOtherWaysToStart);
        }
    }

    /// <summary>
    /// The game's extra launch entries (Entries after the first), then each found program that no
    /// entry uses yet, named by its path in the game folder.
    /// </summary>
    private static IEnumerable<LaunchEntry> OtherWaysToStart(Game game)
    {
        var used = new HashSet<string>(game.Entries.Select(e => e.ExeRelativePath), StringComparer.OrdinalIgnoreCase);
        return game.Entries.Skip(1)
            .Concat(game.CandidateExes.Where(c => !used.Contains(c)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(c => new LaunchEntry(c, c)));
    }

    /// <summary>Game > Other ways to start > an item: starts that entry, if the game is still in the list.</summary>
    private void StartFromMenu(Game game, LaunchEntry entry)
    {
        if (_library.Games.Contains(game))
        {
            StartGame(game, entry, choiceChanged: false);
        }
        else
        {
            FocusSelectedGame();
        }
    }

    /// <summary>
    /// Enter or Game > Play. A game whose program is not confirmed yet opens the confirm dialog
    /// first; otherwise its main entry is started.
    /// </summary>
    private void PlaySelected()
    {
        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"PlaySelected: selected row '{_gamesList.SelectedItem}', game={(SelectedGame is null ? "none (placeholder)" : "yes")}");
        }

        if (RequireGame() is not { } game)
        {
            return; // A placeholder row: nothing to play; RequireGame said so.
        }

        // A folder that has gone since the last scan: say so, rather than asking which of its
        // (vanished) programs to start. The same message as when a confirmed program is not found.
        // With no games folder a relative game folder counts as missing (never the working directory).
        if (!GameFolders.Exists(game.FolderPath, _library.GamesRoot, Directory.Exists))
        {
            FocusSelectedGame();
            _announcer.Error(Format(Strings.GameMissing, game.DisplayName));
            return;
        }

        // The folder is there (checked above), so a "Missing" status is out of date: a game marked
        // missing whose folder came back is treated like any other, and a choice of program is
        // offered when it has no confirmed one.
        bool needsChoice = game.CandidateExes.Count > 0
            && (game.Status == GameStatus.NeedsConfirmation || game.Entries.Count == 0);
        if (needsChoice)
        {
            ConfirmAndPlay(game);
        }
        else if (game.Entries.Count == 0)
        {
            FocusSelectedGame();
            _announcer.Error(Format(Strings.NoProgram, game.DisplayName));
        }
        else
        {
            StartGame(game, game.Entries[0], choiceChanged: false);
        }
    }

    /// <summary>
    /// Asks which program starts the game. OK makes it the main entry and confirms it, so the game
    /// is not asked about again, then starts it. Escape starts nothing and changes nothing.
    /// Not while a scan runs (as Edit details): its result would be merged into the game while the
    /// dialog is open, so the program chosen could belong to an older list.
    /// </summary>
    private void ConfirmAndPlay(Game game)
    {
        if (_scanCts is not null)
        {
            FocusSelectedGame();
            _announcer.Info(Strings.WaitForScan);
            return;
        }

        string? chosen;
        using (var dialog = new ConfirmProgramDialog(game))
        {
            dialog.ShowDialog(this);
            chosen = dialog.ChosenRelativePath;
        }

        FocusSelectedGame();
        if (chosen is null)
        {
            return;
        }

        // Belt and braces: the game must still be in the list and still offer that program.
        if (!_library.Games.Contains(game)
            || !game.CandidateExes.Contains(chosen, StringComparer.OrdinalIgnoreCase))
        {
            _announcer.Info(Strings.WaitForScan);
            return;
        }

        if (game.Entries.Count == 0)
        {
            game.Entries.Add(new LaunchEntry(game.DisplayName, chosen));
        }
        else if (!string.Equals(game.Entries[0].ExeRelativePath, chosen, StringComparison.OrdinalIgnoreCase))
        {
            // Another program: its arguments and working folder (if any) belonged to the old one.
            game.Entries[0] = new LaunchEntry(game.Entries[0].Name, chosen);
        }

        game.Confirmed = true;
        game.Status = GameStatus.Ok;
        _libraryChanged = true;
        RefillList(); // The row loses "please confirm program"; the same game stays selected.
        StartGame(game, game.Entries[0], choiceChanged: true);
    }

    /// <summary>
    /// Starts one of the game's programs in its own folder (the shell does not wait for it), saves
    /// the library (last played, and any new choice), and tells the user what went wrong, if
    /// anything. On success the window is minimised when the setting asks for it.
    /// </summary>
    private void StartGame(Game game, LaunchEntry entry, bool choiceChanged)
    {
        LaunchResult result;
        try
        {
            result = _launcher.Launch(game, entry, _library.GamesRoot);
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or AccessViolationException
            or System.Runtime.InteropServices.SEHException))
        {
            // GameLauncher handles Win32Exception; anything else from the shell gets a plain message.
            // The exception's own text is never spoken; it goes only to the test-only log.
            if (TestKeyLog.Enabled)
            {
                TestKeyLog.Write($"StartGame '{game.DisplayName}': launch threw {ex.GetType().FullName}: {ex.Message}");
            }

            result = new LaunchResult(LaunchOutcome.Failed, null);
        }

        bool started = result.Outcome == LaunchOutcome.Started;
        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write(
                $"StartGame '{game.DisplayName}' entry '{entry.ExeRelativePath}': outcome={result.Outcome}, " +
                $"error code={result.ErrorCode?.ToString(CultureInfo.InvariantCulture) ?? "none"}, detail='{result.Detail}'");
        }

        if (started)
        {
            _libraryChanged = true; // Launch set LastPlayed.
        }

        bool saveFailed = (started || choiceChanged) && _libraryChanged && !TrySaveLibrary();
        string? problem = result.Outcome switch
        {
            LaunchOutcome.NotFound => Format(Strings.GameMissing, game.DisplayName),
            LaunchOutcome.Failed => Format(FailureText(result.ErrorCode), game.DisplayName),
            _ => null,
        };

        string? message = CombineMessages(problem, saveFailed ? Strings.LibraryNotSaved : null);
        if (message is not null)
        {
            _announcer.Error(message);
        }
        else
        {
            // The game is taking the screen; a spoken message would talk over it.
            _announcer.Status(Format(Strings.GameStarted, game.DisplayName));
        }

        // Enter, Game > Play and Other ways to start all end with focus on the same game: a menu
        // opened through UI Automation can leave Windows focus on the form when it closes.
        FocusSelectedGame();

        if (started && _settings.MinimizeAfterLaunch)
        {
            WindowState = FormWindowState.Minimized;
        }
    }

    /// <summary>Game > Other documents, for a game that has none (or on the placeholder row).</summary>
    private void AnnounceNoOtherDocuments()
    {
        if (RequireGame() is not null)
        {
            FocusSelectedGame();
            _announcer.Info(Strings.NoOtherDocuments);
        }
    }

    /// <summary>Ctrl+R or Game > Open readme: opens the game's readme, or says it has none.</summary>
    private void OpenReadme()
    {
        if (RequireGame() is not { } game)
        {
            return;
        }

        if (string.IsNullOrEmpty(game.ReadmeRelativePath))
        {
            FocusSelectedGame();
            _announcer.Info(Format(Strings.NoReadme, game.DisplayName));
            return;
        }

        string readme = game.ReadmeRelativePath;
        LaunchResult result = TryOpen(() => _launcher.OpenDocument(game, readme, _library.GamesRoot), $"readme of '{game.DisplayName}'");
        ReportOpen(
            result,
            Format(Strings.ReadmeNotFound, game.DisplayName),
            Format(Strings.ReadmeNotOpened, game.DisplayName),
            Format(Strings.ReadmeOpened, game.DisplayName));
    }

    /// <summary>Game > Other documents > a document: opens it, if the game is still in the list.</summary>
    private void OpenDocumentFromMenu(Game game, string document)
    {
        if (!_library.Games.Contains(game))
        {
            FocusSelectedGame();
            return;
        }

        LaunchResult result = TryOpen(() => _launcher.OpenDocument(game, document, _library.GamesRoot), $"document '{document}'");
        ReportOpen(
            result,
            Format(Strings.DocumentNotFound, document),
            Format(Strings.DocumentNotOpened, document),
            Format(Strings.DocumentOpened, document));
    }

    /// <summary>
    /// Ctrl+W or Game > Open website: opens the game's website in the default browser. A game with no
    /// website says so and offers Edit details (Yes opens it, for the same game).
    /// </summary>
    private void OpenWebsite()
    {
        if (RequireGame() is not { } game)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(game.Website))
        {
            FocusSelectedGame();
            _announcer.Status(Format(Strings.NoWebsite, game.DisplayName));
            DialogResult answer = MessageBox.Show(
                this,
                Format(Strings.NoWebsiteQuestion, game.DisplayName),
                Strings.NoWebsiteTitle,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button1);
            FocusSelectedGame();
            if (answer == DialogResult.Yes && ReferenceEquals(SelectedGame, game))
            {
                BeginInvoke(EditSelected);
            }

            return;
        }

        string website = game.Website;
        LaunchResult result = TryOpen(() => _launcher.OpenWebsite(website), $"website of '{game.DisplayName}'");
        ReportOpen(
            result,
            Format(Strings.WebsiteNotOpened, game.DisplayName),
            Format(Strings.WebsiteNotOpened, game.DisplayName),
            Format(Strings.WebsiteOpened, game.DisplayName));
    }

    /// <summary>Ctrl+O or Game > Open game folder: opens the game's folder in File Explorer.</summary>
    private void OpenGameFolder()
    {
        if (RequireGame() is not { } game)
        {
            return;
        }

        LaunchResult result = TryOpen(() => _launcher.OpenFolder(game, _library.GamesRoot), $"folder of '{game.DisplayName}'");
        ReportOpen(
            result,
            Format(Strings.GameFolderMissing, game.DisplayName),
            Format(Strings.GameFolderNotOpened, game.DisplayName),
            Format(Strings.GameFolderOpened, game.DisplayName));
    }

    /// <summary>Runs one of the launcher's open commands; anything the shell throws becomes a plain failure.</summary>
    private static LaunchResult TryOpen(Func<LaunchResult> open, string what)
    {
        LaunchResult result;
        try
        {
            result = open();
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or AccessViolationException
            or System.Runtime.InteropServices.SEHException))
        {
            // The exception's own text is never spoken; it goes only to the test-only log.
            if (TestKeyLog.Enabled)
            {
                TestKeyLog.Write($"open {what}: threw {ex.GetType().FullName}: {ex.Message}");
            }

            result = new LaunchResult(LaunchOutcome.Failed, null);
        }

        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write(
                $"open {what}: outcome={result.Outcome}, error code={result.ErrorCode?.ToString(CultureInfo.InvariantCulture) ?? "none"}, " +
                $"detail='{result.Detail}'");
        }

        return result;
    }

    /// <summary>
    /// Focus back on the game, then the result: a failure is spoken; a success goes to the status bar
    /// only, because the opened window takes the screen reader's attention.
    /// </summary>
    private void ReportOpen(LaunchResult result, string notFound, string notOpened, string opened)
    {
        FocusSelectedGame();
        switch (result.Outcome)
        {
            case LaunchOutcome.Started:
                _announcer.Status(opened);
                break;
            case LaunchOutcome.NotFound:
                _announcer.Error(notFound);
                break;
            default:
                _announcer.Error(notOpened);
                break;
        }
    }

    /// <summary>
    /// Plain words for why Windows did not start a program, chosen by its error code. Windows' own
    /// error text is never spoken (it is technical and not always in plain language).
    /// </summary>
    private static string FailureText(int? errorCode) => LaunchFailure.Classify(errorCode) switch
    {
        LaunchFailureReason.NotFound => Strings.GameMissing,
        LaunchFailureReason.AccessDenied => Strings.GameAccessDenied,
        LaunchFailureReason.NotRunnable => Strings.GameNotRunnable,
        LaunchFailureReason.Cancelled => Strings.GameStartCancelled,
        _ => Strings.GameNotStartedNoReason,
    };
}
