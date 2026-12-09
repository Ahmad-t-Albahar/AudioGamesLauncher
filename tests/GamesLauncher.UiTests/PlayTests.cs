using System.Runtime.InteropServices;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.WindowsAPI;
using GamesLauncher.Core.Model;

namespace GamesLauncher.UiTests;

/// <summary>
/// Playing games: Enter and Game > Play, the confirm-program dialog, Other ways to start, launch
/// errors and minimising after a start. The games are copies of tests/TestGame, a windowless
/// program that records its own path, working folder and arguments, so each start is observed from
/// the started program's side. Run only through tools/HiddenDesktopRunner.
/// Expected texts are written out here, not taken from the app, so the tests check what the user hears.
/// </summary>
[TestClass]
public sealed class PlayTests
{
    /// <summary>Long enough for a start or a notification that should not come to have happened.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(1500);

    /// <summary>Starting a .NET program through the shell, and its writing one line.</summary>
    private static readonly TimeSpan LaunchWait = TimeSpan.FromSeconds(15);

    private AppSession? _session;
    private TestGamesFolder? _folder;

    [TestCleanup]
    public void Cleanup()
    {
        try
        {
            _session?.Dispose();
        }
        finally
        {
            _folder?.Dispose();
        }
    }

    [TestMethod]
    public void Enter_OkGame_StartsInItsOwnFolder()
    {
        _folder = new TestGamesFolder();
        string exe = _folder.AddProgram(@"Alpha Strike\Bin\AlphaStrike.exe");
        _folder.AddProgram(@"Beta Racer\BetaRacer.exe");
        Game alpha = Confirmed("Alpha Strike", @"Bin\AlphaStrike.exe");
        _session = AppSession.Start([alpha, Confirmed("Beta Racer", "BetaRacer.exe")], gamesRoot: _folder.Root);
        SelectRow("Alpha Strike");

        PressEnterInList();

        RecordedLaunch launch = WaitForLaunches(1, "Enter on an Ok game should start its program")[0];
        AssertSamePath(exe, launch.ExePath, "The started program");
        AssertSamePath(
            Path.Combine(_folder.Root, "Alpha Strike", "Bin"), launch.WorkingDirectory,
            "The game must be started in the folder its program is in (Alpha Strike\\Bin), so it finds its files.");
        Assert.AreEqual("", launch.Arguments, "No arguments were set");

        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Launches, "Enter should start the game exactly once.");
        Assert.HasCount(0, _session.Notifications, $"A successful start should not be spoken over the game; spoken: {Spoken()}.");
        Assert.AreEqual("Started Alpha Strike", _session.StatusText, "Status bar after the start");
        Assert.AreEqual(WindowVisualState.Normal, _session.MainWindowState, "With 'minimise' off the launcher stays as it was.");
        AssertFocusOnGame("Alpha Strike", "after starting the game");

        Game saved = SavedGame(alpha.Id);
        Assert.IsNotNull(saved.LastPlayed, "The last-played time should be saved to library.json.");
    }

    [TestMethod]
    public void Enter_UnconfirmedGame_ShowsDialogWithBestGuessSelected()
    {
        _folder = new TestGamesFolder();
        Game beta = Unconfirmed(_folder);
        _session = AppSession.Start([Confirmed("Alpha Strike", "AlphaStrike.exe"), beta], gamesRoot: _folder.Root);
        SelectRow("Beta Racer, please confirm program");

        PressEnterInList();

        Window dialog = _session.WaitForDialog("confirmProgramDialog");
        Assert.AreEqual("Choose the program that starts Beta Racer", dialog.Title, "Dialog title");
        ListBox programs = Find(dialog, "programsList").AsListBox();
        Assert.AreEqual(ControlType.List, programs.ControlType, "The programs list's control type");
        Assert.AreEqual("Programs in this game", programs.Name, "The programs list's name");
        CollectionAssert.AreEqual(
            new[] { "BetaRacer.exe", "Editor.exe", @"Tools\Server.exe" },
            programs.Items.Select(i => i.Name).ToArray(),
            "The game's programs, best guess first");
        Assert.AreEqual("BetaRacer.exe", programs.SelectedItem?.Name, "The best guess should be selected.");
        _session.AssertFocusWithin(
            () => Find(dialog, "programsList"), "programs list", "The dialog should open with focus in the programs list.");
        Assert.AreEqual("OK", Find(dialog, "okButton").Name, "OK button name");
        Assert.AreEqual("Cancel", Find(dialog, "cancelButton").Name, "Cancel button name");
        Assert.HasCount(0, _session.Launches, "Nothing may start before the user confirms.");

        _session.PressKey(programs, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed("confirmProgramDialog"), () => "Escape should close the dialog.");
    }

    [TestMethod]
    public void ConfirmDialog_Enter_LaunchesAndRemembers()
    {
        _folder = new TestGamesFolder();
        Game beta = Unconfirmed(_folder);
        _session = AppSession.Start([Confirmed("Alpha Strike", "AlphaStrike.exe"), beta], gamesRoot: _folder.Root);
        SelectRow("Beta Racer, please confirm program");

        PressEnterInList();
        Window dialog = _session.WaitForDialog("confirmProgramDialog");
        ListBox programs = Find(dialog, "programsList").AsListBox();

        // Choose the second program, not the best guess, so the test proves the choice is used.
        programs.Items.Single(i => i.Name == "Editor.exe").Select();
        AssertEventually(
            () => programs.SelectedItem?.Name == "Editor.exe",
            () => $"UIA SelectionItem.Select on 'Editor.exe' did not take; selected is '{programs.SelectedItem?.Name}'.");
        _session.PressKey(programs, VirtualKeyShort.RETURN);
        AssertEventually(
            () => _session.DialogClosed("confirmProgramDialog"),
            () => "Enter (posted WM_KEYDOWN to the programs list) should close the dialog as OK.");

        RecordedLaunch first = WaitForLaunches(1, "OK should start the chosen program")[0];
        AssertSamePath(Path.Combine(_folder.Root, "Beta Racer", "Editor.exe"), first.ExePath, "The started program");
        AssertSamePath(Path.Combine(_folder.Root, "Beta Racer"), first.WorkingDirectory, "The working folder");
        AssertEventually(
            () => _session.SelectedRowName() == "Beta Racer",
            () => $"The row should no longer ask for confirming; selected row is '{_session.SelectedRowName()}'.");
        AssertFocusOnGame("Beta Racer", "after OK");

        Game saved = SavedGame(beta.Id);
        Assert.IsTrue(saved.Confirmed, "The choice should be saved as confirmed.");
        Assert.AreEqual(GameStatus.Ok, saved.Status, "Saved status");
        Assert.AreEqual("Editor.exe", saved.Entries[0].ExeRelativePath, "The chosen program becomes the main entry.");
        Assert.IsNotNull(saved.LastPlayed, "The last-played time should be saved.");

        // A second Enter starts the remembered program directly, with no dialog.
        PressEnterInList();
        RecordedLaunch second = WaitForLaunches(2, "A second Enter should start the game directly")[1];
        AssertSamePath(Path.Combine(_folder.Root, "Beta Racer", "Editor.exe"), second.ExePath, "The second start");
        Assert.IsTrue(_session.DialogClosed("confirmProgramDialog"), "The second Enter must not ask again.");
        Assert.HasCount(0, _session.Notifications, $"Nothing should be spoken; spoken: {Spoken()}.");
    }

    [TestMethod]
    public void ConfirmDialog_Escape_DoesNotLaunch_FocusBackOnGame()
    {
        _folder = new TestGamesFolder();
        Game beta = Unconfirmed(_folder);
        _session = AppSession.Start([Confirmed("Alpha Strike", "AlphaStrike.exe"), beta], gamesRoot: _folder.Root);
        SelectRow("Beta Racer, please confirm program");
        string libraryPath = Path.Combine(_session.DataFolder, "library.json");
        string savedBefore = File.ReadAllText(libraryPath);

        PressEnterInList();
        Window dialog = _session.WaitForDialog("confirmProgramDialog");
        _session.PressKey(Find(dialog, "programsList"), VirtualKeyShort.ESCAPE);
        AssertEventually(
            () => _session.DialogClosed("confirmProgramDialog"),
            () => "Escape (posted WM_KEYDOWN to the programs list) should close the dialog.");

        Thread.Sleep(QuietPeriod);
        Assert.HasCount(0, _session.Launches, "Escape must not start anything.");
        Assert.HasCount(0, _session.Notifications, $"Escape should say nothing; spoken: {Spoken()}.");
        AssertFocusOnGame("Beta Racer, please confirm program", "after Escape");
        Assert.AreEqual(savedBefore, File.ReadAllText(libraryPath), "Escape must not change library.json.");
    }

    [TestMethod]
    public void Play_DeletedFolder_AnnouncesMissingError()
    {
        _folder = new TestGamesFolder();
        _folder.AddProgram(@"Gone Game\GoneGame.exe");
        _session = AppSession.Start(
            [Confirmed("Alpha Strike", "AlphaStrike.exe"), Confirmed("Gone Game", "GoneGame.exe")], gamesRoot: _folder.Root);
        SelectRow("Gone Game");
        string goneFolder = Path.Combine(_folder.Root, "Gone Game");
        Directory.Delete(goneFolder, recursive: true);
        Assert.IsFalse(Directory.Exists(goneFolder), "The test should have deleted the game's folder.");
        Assert.IsTrue(Directory.Exists(_folder.Root), "Only the game's folder is deleted; the games folder stays.");

        PressEnterInList();

        const string expected =
            "Gone Game could not be started because its program was not found. " +
            "The game may have been moved or deleted. Press F5 to rescan the games folder.";
        AssertEventually(
            () => _session.Notifications.Count >= 1,
            () => $"Enter on a game whose folder was deleted should announce an error. {AppState()}");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Exactly one message; spoken: {Spoken()}.");
        Assert.AreEqual(expected, _session.Notifications[0], "Spoken error");
        Assert.AreEqual(expected, _session.StatusText, "The status bar keeps the error.");
        Assert.HasCount(0, _session.Launches, "Nothing should start.");
        AssertFocusOnGame("Gone Game", "after the error");
    }

    [TestMethod]
    public void Play_UnconfirmedGameFolderDeleted_AnnouncesMissingInsteadOfDialog()
    {
        _folder = new TestGamesFolder();
        Game beta = Unconfirmed(_folder);
        _session = AppSession.Start([Confirmed("Alpha Strike", "AlphaStrike.exe"), beta], gamesRoot: _folder.Root);
        SelectRow("Beta Racer, please confirm program");
        string libraryPath = Path.Combine(_session.DataFolder, "library.json");
        string savedBefore = File.ReadAllText(libraryPath);
        string betaFolder = Path.Combine(_folder.Root, "Beta Racer");
        Directory.Delete(betaFolder, recursive: true);
        Assert.IsFalse(Directory.Exists(betaFolder), "The test should have deleted the game's folder.");

        PressEnterInList();

        const string expected =
            "Beta Racer could not be started because its program was not found. " +
            "The game may have been moved or deleted. Press F5 to rescan the games folder.";
        AssertEventually(
            () => _session.Notifications.Count >= 1,
            () => $"Enter on an unconfirmed game whose folder was deleted should announce an error. {AppState()}");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Exactly one message; spoken: {Spoken()}.");
        Assert.AreEqual(expected, _session.Notifications[0], "Spoken error");
        Assert.IsTrue(
            _session.DialogClosed("confirmProgramDialog"),
            $"No confirm dialog should open for a game whose folder is gone. Other windows: {_session.DescribeOtherAppWindows()}");
        Assert.HasCount(0, _session.Launches, "Nothing should start.");
        AssertFocusOnGame("Beta Racer, please confirm program", "after the error");
        Assert.AreEqual(savedBefore, File.ReadAllText(libraryPath), "library.json must not change.");
    }

    [TestMethod]
    public void Play_ProgramWindowsCannotRun_AnnouncesNotStarted()
    {
        _folder = new TestGamesFolder();
        _folder.AddEmptyFile(@"Broken\Broken.exe"); // Not a program at all: Windows refuses to start it.
        _session = AppSession.Start([Confirmed("Broken", "Broken.exe")], gamesRoot: _folder.Root);
        SelectRow("Broken");

        PressEnterInList();

        AssertEventually(
            () => _session.Notifications.Count >= 1,
            () => $"Enter on a program Windows cannot run should announce an error. Status bar: '{_session.StatusText}'.");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Exactly one message; spoken: {Spoken()}.");
        // Plain words chosen by Windows' error code (an empty file gives ERROR_BAD_EXE_FORMAT, 193);
        // Windows' own error text is never spoken. The app's key log records the code and text.
        Assert.AreEqual(
            "Broken could not be started because its program file is not a program Windows can run.",
            _session.Notifications[0],
            $"Spoken error. App log: {_session.AppKeyLog}");
        Assert.IsNull(SavedGame(_session, "Broken").LastPlayed, "A failed start is not a play.");
        AssertFocusOnGame("Broken", "after the error (the app is still running)");
    }

    [TestMethod]
    public void Play_RelativeFolderWithoutGamesFolder_AnnouncesMissing()
    {
        // A library with no games folder (as after the first run was cancelled) and a game whose
        // folder is relative. The test's working folder has a folder of that name with a real copy of
        // TestGame in it: the app must not look there, so the game is missing and nothing starts.
        _folder = new TestGamesFolder();
        _folder.AddProgram(@"Orphan Game\OrphanGame.exe");
        string libraryJson = """
            {
              "schemaVersion": 1,
              "gamesRoot": null,
              "games": [
                {
                  "id": "6a3c1f00-0000-4000-8000-000000000013",
                  "displayName": "Orphan Game",
                  "nameKey": "orphan game",
                  "folderPath": "Orphan Game",
                  "entries": [ { "name": "Orphan Game", "exeRelativePath": "OrphanGame.exe" } ],
                  "candidateExes": [ "OrphanGame.exe" ],
                  "confirmed": true,
                  "status": "Ok"
                }
              ]
            }
            """;
        _session = AppSession.StartWithRawFiles(
            libraryJson, """{ "scanOnOpen": false, "minimizeAfterLaunch": false }""", workingDirectory: _folder.Root);

        // A library that loads cleanly without a games folder is a first run: close the welcome
        // message and the folder picker without choosing a folder.
        Window welcome = _session.WaitForWindowNamed("Welcome to the Audio Games Launcher");
        _session.PressKey(welcome, VirtualKeyShort.ESCAPE);
        AssertEventually(
            () => _session.WindowNamedClosed("Welcome to the Audio Games Launcher"),
            () => "Escape (posted to the welcome message box) should close it.");
        Window picker = _session.WaitForWindowNamed("Choose the folder that holds your games");
        _session.PressKey(picker, VirtualKeyShort.ESCAPE);
        AssertEventually(
            () => _session.WindowNamedClosed("Choose the folder that holds your games"),
            () => $"Escape (posted to the folder picker) should cancel it. Other windows: {_session.DescribeOtherAppWindows()}");
        AssertEventually(
            () => _session.Notifications.Contains("No games folder was chosen. You can choose one later from the Library menu."),
            () => $"Cancelling the folder picker should say no folder was chosen; spoken: {Spoken()}.");
        int before = _session.Notifications.Count;
        SelectRow("Orphan Game");

        PressEnterInList();

        const string expected =
            "Orphan Game could not be started because its program was not found. " +
            "The game may have been moved or deleted. Press F5 to rescan the games folder.";
        AssertEventually(
            () => _session.Notifications.Count > before,
            () => $"Enter on a game with a relative folder and no games folder should announce an error. {AppState()}");
        Thread.Sleep(QuietPeriod);
        Assert.AreEqual(before + 1, _session.Notifications.Count, $"Exactly one message after Enter; spoken: {Spoken()}.");
        Assert.AreEqual(expected, _session.Notifications[^1], "Spoken error");
        Assert.HasCount(0, _session.Launches, "Nothing may be started from the working directory.");
        AssertFocusOnGame("Orphan Game", "after the error");
    }

    [TestMethod]
    public void OtherWaysToStart_LaunchesExtraEntry()
    {
        _folder = new TestGamesFolder();
        _folder.AddProgram(@"Puerto Bravo\PuertoBravo.exe");
        string server = _folder.AddProgram(@"Puerto Bravo\Server\Server.exe");
        _folder.AddProgram(@"Puerto Bravo\Editor.exe");
        Game puerto = Confirmed("Puerto Bravo", "PuertoBravo.exe");
        puerto.Entries.Add(new LaunchEntry("Puerto Bravo: server", @"Server\Server.exe"));
        puerto.CandidateExes = ["PuertoBravo.exe", @"Server\Server.exe", "Editor.exe"];
        _session = AppSession.Start([Confirmed("Alpha Strike", "AlphaStrike.exe"), puerto], gamesRoot: _folder.Root);
        SelectRow("Puerto Bravo");

        AutomationElement otherWays = _session.ExpandMenu("Game").Single(i => i.Name == "Other ways to start");
        Assert.IsTrue(otherWays.IsEnabled, "Other ways to start should be available for a game with extra ways.");
        AutomationElement[] ways = _session.ExpandSubmenu(otherWays);
        CollectionAssert.AreEqual(
            new[] { "Puerto Bravo: server", "Editor.exe" },
            ways.Select(w => w.Name).ToArray(),
            "The extra entry by its name, then the other found program by its path");

        ways[0].Patterns.Invoke.Pattern.Invoke();

        RecordedLaunch launch = WaitForLaunches(1, "Invoking 'Puerto Bravo: server' should start the server")[0];
        AssertSamePath(server, launch.ExePath, "The started program");
        AssertSamePath(Path.Combine(_folder.Root, "Puerto Bravo", "Server"), launch.WorkingDirectory, "The server's working folder");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Launches, "Exactly one start.");
        AssertFocusOnGame("Puerto Bravo", "after starting from the menu");
        Game saved = SavedGame(puerto.Id);
        Assert.IsNotNull(saved.LastPlayed, "The last-played time should be saved.");
        Assert.AreEqual("PuertoBravo.exe", saved.Entries[0].ExeRelativePath, "The main program is unchanged.");
    }

    [TestMethod]
    public void OtherWaysToStart_NoExtras_SaysSo()
    {
        _folder = new TestGamesFolder();
        _folder.AddProgram(@"Alpha Strike\AlphaStrike.exe");
        _session = AppSession.Start(
            [Confirmed("Alpha Strike", "AlphaStrike.exe"), Confirmed("Beta Racer", "BetaRacer.exe")], gamesRoot: _folder.Root);
        SelectRow("Alpha Strike");

        AutomationElement otherWays = _session.ExpandMenu("Game").Single(i => i.Name == "Other ways to start");
        Assert.IsTrue(otherWays.IsEnabled, "Other ways to start must stay available, or arrow keys skip it.");
        Assert.HasCount(
            0, otherWays.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem)),
            "With nothing extra there is no submenu to open.");

        otherWays.Patterns.Invoke.Pattern.Invoke();

        AssertEventually(
            () => _session.Notifications.Count >= 1,
            () => $"Choosing Other ways to start for a game with none should say so. {AppState()}");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Exactly one message; spoken: {Spoken()}.");
        Assert.AreEqual("This game has no other ways to start.", _session.Notifications[0], "Spoken message");
        Assert.HasCount(0, _session.Launches, "Nothing may start.");
        AssertFocusOnGame("Alpha Strike", "after the message");

        // Keys reach the list again afterwards (the menu used through UIA must not keep them):
        // Enter starts the game.
        PressEnterInList();
        WaitForLaunches(1, "Enter after using the menu should start the game");
    }

    [TestMethod]
    public void GameMenu_Exit_ClosesTheLauncher()
    {
        _session = AppSession.Start([Confirmed("Alpha Strike", "AlphaStrike.exe")]);
        SelectRow("Alpha Strike");

        AutomationElement exit = _session.ExpandMenu("Game").Single(i => i.Name == "Exit");
        exit.Patterns.Invoke.Pattern.Invoke();

        Assert.IsTrue(
            _session.WaitForAppExit(TimeSpan.FromSeconds(10)),
            $"Game > Exit should close the launcher. Windows of the app: {_session.DescribeAppWindows()}");
    }

    [TestMethod]
    public void GameMenu_PlayItem_NamesKeysAndStarts()
    {
        _folder = new TestGamesFolder();
        string exe = _folder.AddProgram(@"Alpha Strike\AlphaStrike.exe");
        Game alpha = Confirmed("Alpha Strike", "AlphaStrike.exe");
        alpha.CandidateExes = ["AlphaStrike.exe"];
        _session = AppSession.Start([alpha], gamesRoot: _folder.Root);

        // On the placeholder row every item stays available (arrow keys skip unavailable ones), and
        // Play says that no game is selected.
        _session.SetFilter("zzz");
        AssertEventually(() => _session.SelectedRowName() == "No games match", () => "The filter should leave only the placeholder.");
        AutomationElement[] items = _session.ExpandMenu("Game");
        string[] unavailable = items.Where(i => !i.IsEnabled).Select(i => i.Name).ToArray();
        Assert.IsEmpty(unavailable, $"No Game menu item may be unavailable on the placeholder row: {string.Join(", ", unavailable)}.");
        int spokenBefore = _session.Notifications.Count;
        items.Single(i => i.Name == "Play").Patterns.Invoke.Pattern.Invoke();
        AssertEventually(
            () => _session.Notifications.Skip(spokenBefore).Contains("No game is selected, because no games match the filter."),
            () => $"Play on the placeholder should say that no game is selected; spoken: {Spoken()}.");
        Assert.HasCount(0, _session.Launches, "Play on the placeholder must start nothing.");
        _session.SetFilter("");
        SelectRow("Alpha Strike");

        items = _session.ExpandMenu("Game");
        CollectionAssert.AreEqual(
            new[] { "Play", "Other ways to start", "Open readme", "Other documents", "Open website", "Open game folder", "Edit details...", "Remove from list...", "Exit" }, items.Select(i => i.Name).ToArray(), "Game menu items");
        AutomationElement play = items[0];
        AutomationElement otherWays = items[1];
        AutomationElement exit = items.Single(i => i.Name == "Exit");
        Assert.AreEqual("Enter", play.Properties.AcceleratorKey.ValueOrDefault, "UIA AcceleratorKey (shortcut) of Play");
        Assert.AreEqual("p", play.Properties.AccessKey.ValueOrDefault ?? "", ignoreCase: true, "UIA AccessKey of Play");
        Assert.AreEqual("o", otherWays.Properties.AccessKey.ValueOrDefault ?? "", ignoreCase: true, "UIA AccessKey of Other ways to start");
        Assert.AreEqual("Alt+F4", exit.Properties.AcceleratorKey.ValueOrDefault, "UIA AcceleratorKey (shortcut) of Exit");
        Assert.AreEqual("x", exit.Properties.AccessKey.ValueOrDefault ?? "", ignoreCase: true, "UIA AccessKey of Exit");
        Assert.IsTrue(exit.IsEnabled, "Exit is always available.");
        Assert.IsTrue(play.IsEnabled, "Play should be available on a game.");

        // Arrow keys skip unavailable items, so Other ways to start stays available even for a game
        // with only one program, and says so when chosen (see OtherWaysToStart_NoExtras_SaysSo).
        Assert.IsTrue(otherWays.IsEnabled, "Other ways to start should stay available for a game with only one program.");

        play.Patterns.Invoke.Pattern.Invoke();

        RecordedLaunch launch = WaitForLaunches(1, "Game > Play should start the game")[0];
        AssertSamePath(exe, launch.ExePath, "The started program");
        AssertFocusOnGame("Alpha Strike", "after Game > Play");
    }

    [TestMethod]
    public void Play_MinimiseSettingOn_MinimisesWindow()
    {
        _folder = new TestGamesFolder();
        _folder.AddProgram(@"Alpha Strike\AlphaStrike.exe");
        _session = AppSession.Start(
            [Confirmed("Alpha Strike", "AlphaStrike.exe")],
            new Settings { ScanOnOpen = false, MinimizeAfterLaunch = true },
            _folder.Root);
        SelectRow("Alpha Strike");
        Assert.AreEqual(WindowVisualState.Normal, _session.MainWindowState, "Before playing the window is not minimised.");

        PressEnterInList();

        WaitForLaunches(1, "Enter should start the game");
        AssertEventually(
            () => _session.MainWindowState == WindowVisualState.Minimized,
            () => $"With 'minimise after starting a game' on, the launcher should minimise; it is {_session.MainWindowState}.");
    }

    [TestMethod]
    public void Enter_MissingGameWhoseFolderIsBack_OffersTheConfirmDialog()
    {
        // Marked missing at the last scan, with no main program; its folder has come back since.
        _folder = new TestGamesFolder();
        _folder.AddProgram(@"Beta Racer\BetaRacer.exe");
        Game beta = AppSession.MakeGame("Beta Racer", GameStatus.Missing);
        beta.Entries = [];
        beta.CandidateExes = ["BetaRacer.exe"];
        _session = AppSession.Start([beta], gamesRoot: _folder.Root);
        SelectRow("Beta Racer, missing");

        PressEnterInList();

        Window dialog = _session.WaitForDialog("confirmProgramDialog");
        ListBox programs = Find(dialog, "programsList").AsListBox();
        CollectionAssert.AreEqual(new[] { "BetaRacer.exe" }, programs.Items.Select(i => i.Name).ToArray(), "The game's programs");
        Assert.IsFalse(
            _session.Notifications.Any(n => n.Contains("could not be started", StringComparison.Ordinal)),
            $"The folder is back, so the game must not be called missing; spoken: {Spoken()}.");

        _session.PressKey(programs, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed("confirmProgramDialog"), () => "Escape should close the dialog.");
        Assert.HasCount(0, _session.Launches, "Escape starts nothing.");
    }

    [TestMethod]
    public void Enter_UnconfirmedGameDuringScan_AsksToWait_AndOpensNoDialog()
    {
        _folder = new TestGamesFolder();
        Game beta = Unconfirmed(_folder);
        _session = AppSession.Start(
            [Confirmed("Alpha Strike", "AlphaStrike.exe"), beta], gamesRoot: _folder.Root, scanGate: true);
        SelectRow("Beta Racer, please confirm program");
        _session.PressKey(_session.GamesList, VirtualKeyShort.F5);
        AssertEventually(
            () => _session.Notifications.Contains("Scanning the games folder"),
            () => $"F5 should start a scan; spoken: {Spoken()}.");

        PressEnterInList();

        const string wait = "The games folder is being scanned. Try again when the scan has finished.";
        AssertEventually(
            () => _session.Notifications.Contains(wait),
            () => $"Enter on an unconfirmed game during a scan should ask to wait; spoken: {Spoken()}. {_session.DescribeScanGate()}");
        Thread.Sleep(QuietPeriod);
        Assert.IsTrue(_session.DialogClosed("confirmProgramDialog"), "No confirm dialog may open during a scan.");
        Assert.HasCount(0, _session.Launches, "Nothing may start during the scan.");
        AssertFocusOnGame("Beta Racer, please confirm program", "after the refusal");
        _session.ReleaseScanGate();
    }

    // Helpers.

    /// <summary>A game whose program is confirmed: one main entry.</summary>
    private static Game Confirmed(string name, string exe)
    {
        Game game = AppSession.MakeGame(name, confirmed: true);
        game.Entries = [new LaunchEntry(name, exe)];
        game.CandidateExes = [exe];
        return game;
    }

    /// <summary>"Beta Racer" with three programs on disk, not confirmed yet; BetaRacer.exe is the best guess.</summary>
    private static Game Unconfirmed(TestGamesFolder folder)
    {
        folder.AddProgram(@"Alpha Strike\AlphaStrike.exe");
        folder.AddProgram(@"Beta Racer\BetaRacer.exe");
        folder.AddProgram(@"Beta Racer\Editor.exe");
        folder.AddProgram(@"Beta Racer\Tools\Server.exe");
        Game game = AppSession.MakeGame("Beta Racer", GameStatus.NeedsConfirmation);
        game.Entries = [new LaunchEntry("Beta Racer", "BetaRacer.exe")];
        game.CandidateExes = ["BetaRacer.exe", "Editor.exe", @"Tools\Server.exe"];
        return game;
    }

    /// <summary>
    /// Moves focus to the games list through UIA, checks that Windows itself (not only UIA) has
    /// focus on the list, then posts Enter to it.
    /// </summary>
    private void PressEnterInList()
    {
        _session!.FocusByUia(_session.GamesList, "games list");
        if (!AppSession.WaitUntil(() => _session.Win32FocusIsOn(_session.GamesList)))
        {
            Assert.Fail(
                $"Before Enter, Windows focus should be on the games list. {_session.DescribeWin32Focus()} " +
                $"Other windows of the app: {_session.DescribeOtherAppWindows()}");
        }

        _session.PressKey(_session.GamesList, VirtualKeyShort.RETURN);
    }

    private IReadOnlyList<RecordedLaunch> WaitForLaunches(int count, string what)
    {
        if (!AppSession.WaitUntil(() => _session!.Launches.Count >= count, LaunchWait))
        {
            Assert.Fail(
                $"{what}, but {_session!.Launches.Count} start(s) were recorded within {LaunchWait.TotalSeconds} seconds " +
                $"(expected {count}). {AppState()}");
        }

        return _session!.Launches;
    }

    /// <summary>For failure messages: what was spoken, the status bar, the selection, Win32 focus and any other window of the app.</summary>
    private string AppState() =>
        $"Spoken: {Spoken()}. Status bar: '{_session!.StatusText}'. Selected row: '{_session.SelectedRowName()}'. " +
        $"Recorded starts: {_session.Launches.Count}. {_session.DescribeWin32Focus()} " +
        $"Other windows of the app (an open dialog or an error dialog would show here): {_session.DescribeOtherAppWindows()}";

    private Game SavedGame(Guid id) => SavedGame(_session!, id);

    private static Game SavedGame(AppSession session, Guid id)
    {
        LoadResult<Library> saved = new LibraryStore(session.DataFolder).LoadLibrary();
        Assert.IsNull(saved.Problem, "The saved library should load cleanly.");
        return saved.Value.Games.Single(g => g.Id == id);
    }

    private static Game SavedGame(AppSession session, string name)
    {
        LoadResult<Library> saved = new LibraryStore(session.DataFolder).LoadLibrary();
        Assert.IsNull(saved.Problem, "The saved library should load cleanly.");
        return saved.Value.Games.Single(g => g.DisplayName == name);
    }

    private static AutomationElement Find(Window dialog, string automationId) =>
        dialog.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
        ?? throw new AssertFailedException($"'{automationId}' was not found in the dialog.");

    private void AssertFocusOnGame(string row, string when)
    {
        _session!.AssertFocusWithin(
            () => _session.GamesList, "games list", $"Focus should be in the games list {when}.");
        Assert.AreEqual(row, _session.SelectedRowName(), $"The same game should be selected {when}.");
    }

    private void SelectRow(string name)
    {
        AssertEventually(
            () => _session!.RowNames().Contains(name),
            () => $"Row '{name}' should be listed; rows are: {string.Join(" | ", _session!.RowNames())}.");
        _session!.GamesList.Items.Single(i => i.Name == name).Select();
        AssertEventually(
            () => _session.SelectedRowName() == name,
            () => $"UIA SelectionItem.Select on '{name}' did not take; selected is '{_session.SelectedRowName()}'.");
    }

    private string Spoken() =>
        _session!.Notifications.Count == 0 ? "(nothing)" : string.Join(" | ", _session.Notifications);

    private static void AssertEventually(Func<bool> condition, Func<string> failureMessage)
    {
        if (!AppSession.WaitUntil(condition))
        {
            Assert.Fail($"{failureMessage()} (waited {AppSession.ShortWait.TotalSeconds} seconds)");
        }
    }

    /// <summary>
    /// Compares two paths to existing files or folders by their long form, so an 8.3 short name in
    /// the temp folder's path (for example USERNA~1) does not make equal paths differ.
    /// </summary>
    private static void AssertSamePath(string expected, string actual, string what) =>
        Assert.AreEqual(LongPath(expected), LongPath(actual), ignoreCase: true, $"{what} (compared as long paths; raw: '{actual}')");

    private static string LongPath(string path)
    {
        string full = Path.GetFullPath(path);
        var buffer = new StringBuilder(1024);
        uint length = GetLongPathNameW(full, buffer, (uint)buffer.Capacity);
        string result = length > 0 && length < buffer.Capacity ? buffer.ToString() : full;
        return result.TrimEnd(Path.DirectorySeparatorChar);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathNameW(string shortPath, StringBuilder longPath, uint bufferLength);
}
