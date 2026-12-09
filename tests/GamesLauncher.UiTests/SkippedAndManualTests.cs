using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.WindowsAPI;
using GamesLauncher.Core.Model;
using GamesLauncher.Core.Scanning;

namespace GamesLauncher.UiTests;

/// <summary>
/// Library > Skipped folders and Library > Add a game by hand. The standard Open dialog is driven
/// only through UIA: its File name box gets the full path through the Value pattern and Open is
/// invoked through the Invoke pattern; it runs in the app's own process. No program is started.
/// Run only through tools/HiddenDesktopRunner.
/// Expected texts are written out here, not taken from the app, so the tests check what the user hears.
/// </summary>
[TestClass]
public sealed class SkippedAndManualTests
{
    /// <summary>Long enough for a notification that should not come to have happened.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(700);

    /// <summary>A scan of a small folder.</summary>
    private static readonly TimeSpan ScanWait = TimeSpan.FromSeconds(15);

    private const string SkippedDialogId = "skippedFoldersDialog";
    private const string EditDialogId = "editDetailsDialog";
    private const string Scanning = "Scanning the games folder";
    private const string NotesOnlyRow = "Notes Only — no game program found";
    private const string OddGameRow = "Odd Game — no game program found";

    private AppSession? _session;
    private TestGamesFolder? _folder;
    private TestGamesFolder? _outside;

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
            _outside?.Dispose();
        }
    }

    [TestMethod]
    public void Skipped_ListsFoldersWithReasons()
    {
        _folder = new TestGamesFolder();
        _folder.AddEmptyFile(@"Alpha Strike\AlphaStrike.exe");
        _folder.AddEmptyFile(@"Notes Only\readme.txt"); // no program
        _folder.AddEmptyFile(@"Odd Game\lib\OddGame.exe"); // only in a bundled-tools folder, so not found
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")], gamesRoot: _folder.Root);
        SelectRow("Alpha Strike");

        // No scan has run yet, so the command scans first, says so once, and then opens the dialog.
        Window dialog = _session.OpenDialogFromMenu("Library", "Skipped folders...", SkippedDialogId);
        Assert.AreEqual("Skipped folders", dialog.Title, "Dialog title");
        ListBox list = Find(dialog, "skippedList").AsListBox();
        CollectionAssert.AreEqual(new[] { NotesOnlyRow, OddGameRow }, Rows(list), "Skipped folders with their reasons");
        Assert.AreEqual(NotesOnlyRow, list.SelectedItem?.Name, "The first row is selected.");
        _session.AssertFocusWithin(() => Find(dialog, "skippedList"), "skipped folders list", "The dialog should open with focus in the list.");
        AssertFields(
            dialog,
            [
                ("skippedList", ControlType.List, "Folders that were skipped", "Alt+F"),
                ("addAnywayButton", ControlType.Button, "Add anyway...", "Alt+A"),
                ("closeButton", ControlType.Button, "Close", "Alt+C"),
            ]);

        Thread.Sleep(QuietPeriod);
        CollectionAssert.AreEqual(
            new[] { Scanning }, _session.Notifications.ToArray(),
            $"The scan is said once, and its summary is not spoken over the dialog; spoken: {Spoken()}.");

        _session.PressKey(list, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(SkippedDialogId), () => "Escape (posted to the list) should close the dialog.");
        AssertFocusOnGame("Alpha Strike", "after Escape");
        Assert.AreEqual(
            "Found 1 games, 0 need confirming, 0 missing, 2 folders skipped.", _session.StatusText,
            "The scan's summary is kept in the status bar.");

        // Opened again, the folders of that scan are listed at once, without another scan. Close closes it.
        dialog = _session.OpenDialogFromMenu("Library", "Skipped folders...", SkippedDialogId);
        CollectionAssert.AreEqual(new[] { NotesOnlyRow, OddGameRow }, Rows(Find(dialog, "skippedList").AsListBox()), "Rows when opened again");
        Find(dialog, "closeButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed(SkippedDialogId), () => "Close should close the dialog.");
        AssertFocusOnGame("Alpha Strike", "after Close");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Opening the dialog again scans nothing and says nothing; spoken: {Spoken()}.");
    }

    [TestMethod]
    public void Skipped_NoneSkipped_ShowsPlaceholderAndAddAnywaySaysWhy()
    {
        _folder = new TestGamesFolder();
        _folder.AddEmptyFile(@"Alpha Strike\AlphaStrike.exe");
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")], gamesRoot: _folder.Root);

        Window dialog = _session.OpenDialogFromMenu("Library", "Skipped folders...", SkippedDialogId);
        ListBox list = Find(dialog, "skippedList").AsListBox();
        CollectionAssert.AreEqual(new[] { "No folders were skipped." }, Rows(list), "The placeholder row");
        Assert.AreEqual("No folders were skipped.", list.SelectedItem?.Name, "The placeholder row is selected.");
        Thread.Sleep(QuietPeriod);
        int before = _session.Notifications.Count;

        // The button stays available and explains itself.
        AutomationElement addAnyway = Find(dialog, "addAnywayButton");
        Assert.IsTrue(addAnyway.IsEnabled, "Add anyway stays available.");
        addAnyway.AsButton().Invoke();
        AssertEventually(
            () => _session.Notifications.Count > before,
            () => $"Add anyway with no folder should say why; spoken: {Spoken()}. Other windows: {_session.DescribeOtherAppWindows()}");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(before + 1, _session.Notifications, $"Exactly one message; spoken: {Spoken()}.");
        Assert.AreEqual("No folder is selected, because no folders were skipped.", _session.Notifications[^1], "Spoken after Add anyway");
        Assert.IsFalse(_session.DialogClosed(SkippedDialogId), "The dialog stays open.");
        _session.AssertFocusWithin(() => Find(dialog, "skippedList"), "skipped folders list", "After the message, focus should be in the list.");

        _session.PressKey(Find(dialog, "skippedList"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(SkippedDialogId), () => "Escape should close the dialog.");
        AssertFocusOnGame("Alpha Strike", "after Escape");
    }

    [TestMethod]
    public void AddAnyway_CreatesConfirmedGame_LaterRescanKeepsIt()
    {
        _folder = new TestGamesFolder();
        _folder.AddEmptyFile(@"Alpha Strike\AlphaStrike.exe");
        _folder.AddEmptyFile(@"Notes Only\readme.txt");
        string oddExe = _folder.AddEmptyFile(@"Odd Game\lib\OddGame.exe");
        _folder.AddEmptyFile(@"Odd Game\readme.txt");
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")], gamesRoot: _folder.Root);
        SelectRow("Alpha Strike");

        Window dialog = _session.OpenDialogFromMenu("Library", "Skipped folders...", SkippedDialogId);
        ListBox list = Find(dialog, "skippedList").AsListBox();
        list.Items.Single(i => i.Name == OddGameRow).Select();
        AssertEventually(() => list.SelectedItem?.Name == OddGameRow, () => "Selecting the Odd Game row did not take.");

        Find(dialog, "addAnywayButton").AsButton().Invoke();
        _session.ChooseFileInOpenDialog("Choose the program in Odd Game", oddExe);

        // The skipped folder becomes the game, and Edit details opens for it.
        Window edit = _session.WaitForDialog(EditDialogId);
        Assert.AreEqual("Edit details of Odd Game", edit.Title, "Edit details opens next for the new game.");
        Assert.IsTrue(_session.DialogClosed(SkippedDialogId), "The Skipped folders dialog closed.");
        Assert.AreEqual("Odd Game", Find(edit, "nameBox").AsTextBox().Text, "The name comes from the folder.");
        _session.PressKey(Find(edit, "nameBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(EditDialogId), () => "Escape should close Edit details.");

        // Cancel in Edit details keeps the game.
        AssertFocusOnGame("Odd Game", "after Edit details was cancelled");
        CollectionAssert.AreEqual(new[] { "Alpha Strike", "Odd Game" }, _session.RowNames(), "Rows after adding");
        Game added = SavedGames().Single(g => g.DisplayName == "Odd Game");
        Assert.IsTrue(added.AddedByHand, "Added by hand");
        Assert.IsTrue(added.Confirmed, "Confirmed, so rescans keep the program");
        Assert.AreEqual(GameStatus.Ok, added.Status, "Status");
        Assert.AreEqual("Odd Game", added.FolderPath, "Inside the games folder, the folder is stored relative.");
        CollectionAssert.AreEqual(new[] { new LaunchEntry("Odd Game", @"lib\OddGame.exe") }, added.Entries, "The chosen program");
        Assert.AreEqual("readme.txt", added.ReadmeRelativePath, "The folder's readme is found.");

        // A later rescan keeps the game as it is and no longer counts its folder as skipped.
        int before = _session.Notifications.Count;
        PressKeyInList(VirtualKeyShort.F5);
        const string summary = "Found 2 games, 0 need confirming, 0 missing, 1 folders skipped.";
        if (!AppSession.WaitUntil(() => _session.Notifications.Skip(before).Contains(summary), ScanWait))
        {
            Assert.Fail($"F5 should scan and announce '{summary}'; spoken: {Spoken()}.");
        }

        CollectionAssert.AreEqual(new[] { "Alpha Strike", "Odd Game" }, _session.RowNames(), "Rows after the rescan");
        Assert.AreEqual("Odd Game", _session.SelectedRowName(), "The new game stays selected.");
        Game[] saved = SavedGames();
        Assert.HasCount(2, saved, "The rescan adds nothing.");
        Game kept = saved.Single(g => g.Id == added.Id);
        Assert.AreEqual(GameStatus.Ok, kept.Status, "Status after the rescan");
        Assert.IsTrue(kept.Confirmed, "Still confirmed");
        CollectionAssert.AreEqual(added.Entries, kept.Entries, "The program is kept.");

        // The folder is now a game, so it is no longer offered.
        dialog = _session.OpenDialogFromMenu("Library", "Skipped folders...", SkippedDialogId);
        CollectionAssert.AreEqual(new[] { NotesOnlyRow }, Rows(Find(dialog, "skippedList").AsListBox()), "Skipped folders after adding");
        _session.PressKey(Find(dialog, "skippedList"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(SkippedDialogId), () => "Escape should close the dialog.");
        Assert.IsTrue(File.Exists(oddExe), "No file may be moved or deleted.");
    }

    [TestMethod]
    public void ManualGameOutsideRoot_SurvivesRescan()
    {
        _folder = new TestGamesFolder();
        _folder.AddEmptyFile(@"Alpha Strike\AlphaStrike.exe");
        _outside = new TestGamesFolder();
        string spaceExe = _outside.AddEmptyFile(@"Space Rescue 1.5\SpaceRescue.exe");
        _outside.AddEmptyFile(@"Space Rescue 1.5\readme.txt");
        // As stored: the full path in long names (the temp folder may be given in short 8.3 names).
        string spaceFolder = FolderPaths.Canonical(Path.GetDirectoryName(spaceExe)!);
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")], gamesRoot: _folder.Root);
        SelectRow("Alpha Strike");

        _session.InvokeMenuItem("Library", "Add a game by hand...");
        _session.ChooseFileInOpenDialog("Choose the game's program", spaceExe);

        Window edit = _session.WaitForDialog(EditDialogId);
        Assert.AreEqual("Edit details of Space Rescue", edit.Title, "Edit details opens next, named from the program's folder.");
        _session.PressKey(Find(edit, "nameBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(EditDialogId), () => "Escape should close Edit details.");
        AssertFocusOnGame("Space Rescue", "after Edit details was cancelled");

        Game added = SavedGames().Single(g => g.DisplayName == "Space Rescue");
        Assert.AreEqual(spaceFolder, added.FolderPath, "Outside the games folder, the full folder is stored.");
        Assert.IsTrue(added.AddedByHand, "Added by hand");
        Assert.IsTrue(added.Confirmed, "Confirmed");
        Assert.AreEqual(GameStatus.Ok, added.Status, "Status");
        Assert.AreEqual("1.5", added.DetectedVersion, "Version from the folder's name");
        CollectionAssert.AreEqual(new[] { new LaunchEntry("Space Rescue", "SpaceRescue.exe") }, added.Entries, "The chosen program");
        Assert.AreEqual("readme.txt", added.ReadmeRelativePath, "The folder's readme is found.");

        int before = _session.Notifications.Count;
        PressKeyInList(VirtualKeyShort.F5);
        const string summary = "Found 2 games, 0 need confirming, 0 missing, 0 folders skipped.";
        if (!AppSession.WaitUntil(() => _session.Notifications.Skip(before).Contains(summary), ScanWait))
        {
            Assert.Fail($"F5 should scan and announce '{summary}'; spoken: {Spoken()}.");
        }

        CollectionAssert.AreEqual(new[] { "Alpha Strike", "Space Rescue" }, _session.RowNames(), "Rows after the rescan: not missing, not twice");
        Assert.AreEqual("Space Rescue", _session.SelectedRowName(), "The game stays selected.");
        Game kept = SavedGames().Single(g => g.Id == added.Id);
        Assert.AreEqual(GameStatus.Ok, kept.Status, "Saved status after the rescan");
        Assert.AreEqual(spaceFolder, kept.FolderPath, "The folder is unchanged.");
    }

    [TestMethod]
    public void AddByHand_FolderAlreadyInList_SelectsThatGameAndSaysSo()
    {
        _folder = new TestGamesFolder();
        string alphaExe = _folder.AddEmptyFile(@"Alpha Strike\AlphaStrike.exe");
        _folder.AddEmptyFile(@"Beta Racer\BetaRacer.exe");
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")], gamesRoot: _folder.Root);
        string libraryPath = Path.Combine(_session.DataFolder, "library.json");
        string savedBefore = File.ReadAllText(libraryPath);

        // The filter hides Alpha Strike, so the app must clear it to show and select that game.
        _session.SetFilter("beta");
        AssertEventually(() => _session.RowNames().SequenceEqual(["Beta Racer"]), () => $"The filter should leave Beta Racer; rows: {RowsText()}.");

        _session.InvokeMenuItem("Library", "Add a game by hand...");
        _session.ChooseFileInOpenDialog("Choose the game's program", alphaExe);

        const string expected = "Alpha Strike is already in the list, so it was not added again.";
        AssertEventually(() => _session.Notifications.Contains(expected), () => $"Adding a folder already in the list should say so; spoken: {Spoken()}.");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Exactly one message; spoken: {Spoken()}.");
        Assert.IsTrue(_session.DialogClosed(EditDialogId), "Edit details does not open for a game that was not added.");
        Assert.AreEqual("", _session.FilterBox.Text, "The filter is cleared to show the game.");
        CollectionAssert.AreEqual(new[] { "Alpha Strike", "Beta Racer" }, _session.RowNames(), "Rows: nothing added");
        AssertFocusOnGame("Alpha Strike", "after the message");
        Assert.AreEqual(savedBefore, File.ReadAllText(libraryPath), "library.json is not changed.");
    }

    [TestMethod]
    public void Skipped_AllAdded_PlaceholderSaysSo()
    {
        _folder = new TestGamesFolder();
        _folder.AddEmptyFile(@"Alpha Strike\AlphaStrike.exe");
        _folder.AddEmptyFile(@"Odd Game\lib\OddGame.exe"); // skipped by the scan, but already added by hand
        Game odd = AppSession.MakeGame("Odd Game", confirmed: true); // A game added by hand is always confirmed.
        odd.AddedByHand = true;
        odd.Entries = [new LaunchEntry("Odd Game", @"lib\OddGame.exe")];
        odd.CandidateExes = [@"lib\OddGame.exe"];
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), odd], gamesRoot: _folder.Root);

        Window dialog = _session.OpenDialogFromMenu("Library", "Skipped folders...", SkippedDialogId);
        ListBox list = Find(dialog, "skippedList").AsListBox();
        CollectionAssert.AreEqual(new[] { "All skipped folders have been added." }, Rows(list), "The placeholder says why the list is empty.");
        Thread.Sleep(QuietPeriod);
        int before = _session.Notifications.Count;

        Find(dialog, "addAnywayButton").AsButton().Invoke();
        AssertEventually(() => _session.Notifications.Count > before, () => $"Add anyway should say why nothing happens; spoken: {Spoken()}.");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(before + 1, _session.Notifications, $"Exactly one message; spoken: {Spoken()}.");
        Assert.AreEqual(
            "No folder is selected, because all skipped folders have been added.", _session.Notifications[^1], "Spoken after Add anyway");
        _session.PressKey(Find(dialog, "skippedList"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(SkippedDialogId), () => "Escape should close the dialog.");
    }

    [TestMethod]
    public void Skipped_ScanFails_SaysOneErrorAndOpensNoDialog()
    {
        // A games folder that does not exist (never created).
        string root = Path.Combine(Path.GetTempPath(), "gl-gone-" + Guid.NewGuid().ToString("N"));
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")], gamesRoot: root);
        SelectRow("Alpha Strike");

        _session.InvokeMenuItem("Library", "Skipped folders...");
        string error = $"The games folder {root} could not be read, so the list was not changed.";
        if (!AppSession.WaitUntil(() => _session.Notifications.Contains(error), ScanWait))
        {
            Assert.Fail($"The failed scan should be announced; spoken: {Spoken()}.");
        }

        Thread.Sleep(QuietPeriod);
        CollectionAssert.AreEqual(
            new[] { Scanning, error }, _session.Notifications.ToArray(), $"The scan and exactly one error; spoken: {Spoken()}.");
        Assert.IsTrue(_session.DialogClosed(SkippedDialogId), "No Skipped folders dialog may open after a failed scan.");
        AssertFocusOnGame("Alpha Strike", "after the failed scan");
    }

    [TestMethod]
    public void Skipped_ScanEndsWhileAnotherDialogIsOpen_DoesNotOpenOverIt()
    {
        _folder = new TestGamesFolder();
        _folder.AddEmptyFile(@"Alpha Strike\AlphaStrike.exe");
        _folder.AddEmptyFile(@"Notes Only\readme.txt");

        // The scan is held by a gate until Settings is open: the order no longer depends on how long a
        // UIA menu takes (a 4-second time hold lost that race: Skipped folders opened first and
        // Settings opened over it). No scan runs at startup.
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")], gamesRoot: _folder.Root, scanGate: true);
        SelectRow("Alpha Strike");

        _session.InvokeMenuItem("Library", "Skipped folders...");
        AssertEventually(() => _session.Notifications.Contains(Scanning), () => $"The scan should be announced; spoken: {Spoken()}.");
        Window settings = _session.OpenDialogFromMenu("Settings", "Launcher settings...", "settingsDialog");
        const string expected = "Skipped folders was not opened because another window is open.";
        if (!_session.DialogClosed(SkippedDialogId) || _session.Notifications.Contains(expected))
        {
            Assert.Fail(
                $"The scan ended before the test released its gate, so Settings was not open first. " +
                $"{_session.DescribeScanGate()} Spoken: {Spoken()}.");
        }

        _session.ReleaseScanGate();
        if (!AppSession.WaitUntil(() => _session.Notifications.Contains(expected), ScanWait))
        {
            Assert.Fail(
                $"When the scan ends under another dialog, the app should say so; spoken: {Spoken()}. {_session.DescribeScanGate()}");
        }

        Assert.IsTrue(_session.DialogClosed(SkippedDialogId), "The Skipped folders dialog must not open over Settings.");
        Assert.IsFalse(_session.DialogClosed("settingsDialog"), "Settings stays open.");
        _session.PressKey(Find(settings, "scanOnOpenBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed("settingsDialog"), () => "Escape should close Settings.");
        AssertFocusOnGame("Alpha Strike", "after Settings closed");
        Thread.Sleep(QuietPeriod);
        CollectionAssert.AreEqual(new[] { Scanning, expected }, _session.Notifications.ToArray(), $"Spoken: {Spoken()}.");
        Assert.IsTrue(_session.DialogClosed(SkippedDialogId), "The dialog does not open later either.");
    }

    [TestMethod]
    public void AddAnyway_RefusesNonProgramAndFileOutsideFolder()
    {
        _folder = new TestGamesFolder();
        _folder.AddEmptyFile(@"Alpha Strike\AlphaStrike.exe");
        _folder.AddEmptyFile(@"Odd Game\lib\OddGame.exe");
        string oddReadme = _folder.AddEmptyFile(@"Odd Game\readme.txt");
        _outside = new TestGamesFolder();
        string otherExe = _outside.AddEmptyFile(@"Other Game\OtherGame.exe");
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")], gamesRoot: _folder.Root);

        Window dialog = _session.OpenDialogFromMenu("Library", "Skipped folders...", SkippedDialogId);
        CollectionAssert.AreEqual(new[] { OddGameRow }, Rows(Find(dialog, "skippedList").AsListBox()), "Skipped folders");
        Thread.Sleep(QuietPeriod);
        int before = _session.Notifications.Count;

        // A file in the folder that is not a program.
        Find(dialog, "addAnywayButton").AsButton().Invoke();
        _session.ChooseFileInOpenDialog("Choose the program in Odd Game", oddReadme);
        AssertEventually(() => _session.Notifications.Count > before, () => $"A file that is not a program should be refused; spoken: {Spoken()}.");
        Assert.AreEqual("Choose a program file, one whose name ends in .exe.", _session.Notifications[^1], "Spoken refusal");
        Assert.IsFalse(_session.DialogClosed(SkippedDialogId), "The dialog stays open.");
        _session.AssertFocusWithin(() => Find(dialog, "addAnywayButton"), "Add anyway button", "After the refusal, focus should be on Add anyway.");

        // A program outside the skipped folder.
        Find(dialog, "addAnywayButton").AsButton().Invoke();
        _session.ChooseFileInOpenDialog("Choose the program in Odd Game", otherExe);
        AssertEventually(() => _session.Notifications.Count > before + 1, () => $"A program elsewhere should be refused; spoken: {Spoken()}.");
        Assert.AreEqual("Choose a program inside the folder Odd Game.", _session.Notifications[^1], "Spoken refusal");
        Assert.IsFalse(_session.DialogClosed(SkippedDialogId), "The dialog stays open.");
        _session.AssertFocusWithin(() => Find(dialog, "addAnywayButton"), "Add anyway button", "After the refusal, focus should be on Add anyway.");

        Thread.Sleep(QuietPeriod);
        Assert.HasCount(before + 2, _session.Notifications, $"One message per refusal; spoken: {Spoken()}.");
        _session.PressKey(Find(dialog, "addAnywayButton"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(SkippedDialogId), () => "Escape should close the dialog.");
        Assert.IsTrue(_session.DialogClosed(EditDialogId), "Nothing was added, so Edit details does not open.");
        CollectionAssert.AreEqual(new[] { "Alpha Strike" }, _session.RowNames(), "Nothing was added.");
        Assert.IsFalse(SavedGames().Any(g => g.DisplayName is "Odd Game" or "Other Game"), "Nothing was saved as a game.");
    }

    [TestMethod]
    public void AddByHand_SaveFails_SaysSoKeepsGameAndOpensNoEditDetails()
    {
        _outside = new TestGamesFolder();
        string spaceExe = _outside.AddEmptyFile(@"Space Rescue\SpaceRescue.exe");
        _session = AppSession.Start(
            prepareDataFolder: data =>
            {
                // A corrupt library.json that cannot be backed up (a folder is in the backup's
                // place), so the store refuses to overwrite it.
                File.WriteAllText(Path.Combine(data, "library.json"), "[[[");
                Directory.CreateDirectory(Path.Combine(data, "library.json.bad"));
            });

        // The load problem is announced first.
        if (!AppSession.WaitUntil(() => _session.Notifications.Count >= 1, ScanWait))
        {
            Assert.Fail($"The library load problem should be announced at startup. Status bar: '{_session.StatusText}'.");
        }

        Thread.Sleep(QuietPeriod);
        int before = _session.Notifications.Count;

        _session.InvokeMenuItem("Library", "Add a game by hand...");
        _session.ChooseFileInOpenDialog("Choose the game's program", spaceExe);

        const string expected = "The games list could not be saved, so these changes last only until the launcher closes.";
        AssertEventually(() => _session.Notifications.Count > before, () => $"The failed save should be announced; spoken: {Spoken()}.");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(before + 1, _session.Notifications, $"Exactly one message; spoken: {Spoken()}.");
        Assert.AreEqual(expected, _session.Notifications[^1], "Spoken error");
        Assert.IsTrue(_session.DialogClosed(EditDialogId), "Edit details does not open after a failed save.");
        CollectionAssert.AreEqual(new[] { "Space Rescue" }, _session.RowNames(), "The game is kept in the list for this session.");
        AssertFocusOnGame("Space Rescue", "after the failed save");
        Assert.AreEqual("[[[", File.ReadAllText(Path.Combine(_session.DataFolder, "library.json")), "library.json must be left as it was.");
    }

    // Helpers.

    private static string[] Rows(ListBox list) => list.Items.Select(i => i.Name).ToArray();

    private void AssertFields(Window dialog, (string Id, ControlType Type, string Name, string AccessKey)[] fields)
    {
        var problems = new List<string>();
        foreach ((string id, ControlType type, string name, string accessKey) in fields)
        {
            AutomationElement? element = dialog.FindFirstDescendant(cf => cf.ByAutomationId(id));
            if (element is null)
            {
                problems.Add($"{id}: not found");
                continue;
            }

            if (element.ControlType != type)
            {
                problems.Add($"{id}: control type {element.ControlType}, expected {type}");
            }

            if (element.Name != name)
            {
                problems.Add($"{id}: name '{element.Name}', expected '{name}'");
            }

            string actualKey = element.Properties.AccessKey.ValueOrDefault ?? "";
            if (!string.Equals(actualKey, accessKey, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"{id}: access key '{actualKey}', expected '{accessKey}'");
            }
        }

        if (problems.Count > 0)
        {
            Assert.Fail(
                $"Fields of '{dialog.Title}':{Environment.NewLine}{string.Join(Environment.NewLine, problems)}" +
                $"{Environment.NewLine}UIA tree:{Environment.NewLine}{_session!.DumpTree(dialog)}");
        }
    }

    /// <summary>Moves focus to the games list through UIA, checks Windows agrees, then posts the key to it.</summary>
    private void PressKeyInList(VirtualKeyShort key)
    {
        _session!.FocusByUia(_session.GamesList, "games list");
        if (!AppSession.WaitUntil(() => _session.Win32FocusIsOn(_session.GamesList)))
        {
            Assert.Fail(
                $"Before {key}, Windows focus should be on the games list. {_session.DescribeWin32Focus()} " +
                $"Other windows of the app: {_session.DescribeOtherAppWindows()}");
        }

        _session.PressKey(_session.GamesList, key);
    }

    private Game[] SavedGames()
    {
        LoadResult<Library> saved = new LibraryStore(_session!.DataFolder).LoadLibrary();
        Assert.IsNull(saved.Problem, "The saved library should load cleanly.");
        return saved.Value.Games.ToArray();
    }

    private static AutomationElement Find(Window dialog, string automationId) =>
        dialog.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
        ?? throw new AssertFailedException($"'{automationId}' was not found in the dialog '{dialog.Title}'.");

    private void AssertFocusOnGame(string row, string when)
    {
        _session!.AssertFocusWithin(
            () => _session.GamesList, "games list", $"Focus should be in the games list {when}.");
        Assert.AreEqual(row, _session.SelectedRowName(), $"The right game should be selected {when}.");
    }

    private void SelectRow(string name)
    {
        AssertEventually(
            () => _session!.RowNames().Contains(name),
            () => $"Row '{name}' should be listed; rows are: {RowsText()}.");
        _session!.GamesList.Items.Single(i => i.Name == name).Select();
        AssertEventually(
            () => _session.SelectedRowName() == name,
            () => $"UIA SelectionItem.Select on '{name}' did not take; selected is '{_session.SelectedRowName()}'.");
    }

    private string RowsText() => string.Join(" | ", _session!.RowNames());

    private string Spoken() =>
        _session!.Notifications.Count == 0 ? "(nothing)" : string.Join(" | ", _session.Notifications);

    private static void AssertEventually(Func<bool> condition, Func<string> failureMessage)
    {
        if (!AppSession.WaitUntil(condition))
        {
            Assert.Fail($"{failureMessage()} (waited {AppSession.ShortWait.TotalSeconds} seconds)");
        }
    }
}
