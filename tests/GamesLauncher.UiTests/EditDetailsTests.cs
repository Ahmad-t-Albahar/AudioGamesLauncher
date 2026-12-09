using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.WindowsAPI;
using GamesLauncher.Core.Model;

namespace GamesLauncher.UiTests;

/// <summary>
/// The Edit details dialog (F2 or Game > Edit details...) and its small Add dialog. Driven only
/// through UIA patterns and keys posted to the app's own windows. The Browse buttons open the
/// standard Open dialog and are not driven here. Run only through tools/HiddenDesktopRunner.
/// Expected texts are written out here, not taken from the app, so the tests check what the user hears.
/// </summary>
[TestClass]
public sealed class EditDetailsTests
{
    /// <summary>Long enough for a notification that should not come to have happened.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(1500);

    private const string DialogId = "editDetailsDialog";
    private const string EntryDialogId = "launchEntryDialog";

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
    public void F2_OpensWithFocusOnName()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")]);
        SelectRow("Beta Racer");

        PressKeyInList(VirtualKeyShort.F2);

        Window dialog = _session.WaitForDialog(DialogId);
        Assert.AreEqual("Edit details of Beta Racer", dialog.Title, "Dialog title");
        _session.AssertFocusWithin(() => Find(dialog, "nameBox"), "name box", "The dialog should open with focus in the Name box.");
        Assert.AreEqual("Beta Racer", Find(dialog, "nameBox").AsTextBox().Text, "The Name box shows the game's name.");
        Assert.HasCount(0, _session.Notifications, $"Opening the dialog should say nothing; spoken: {Spoken()}.");

        _session.PressKey(Find(dialog, "nameBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(DialogId), () => "Escape (posted to the Name box) should close the dialog.");
        AssertFocusOnGame("Beta Racer", "after Escape");

        // The Game menu offers the same command, showing its key.
        AutomationElement[] items = _session.ExpandMenu("Game");
        CollectionAssert.AreEqual(
            new[] { "Play", "Other ways to start", "Open readme", "Other documents", "Open website", "Open game folder", "Edit details...", "Remove from list...", "Exit" }, items.Select(i => i.Name).ToArray(), "Game menu items");
        AutomationElement edit = items.Single(i => i.Name == "Edit details...");
        Assert.AreEqual("F2", edit.Properties.AcceleratorKey.ValueOrDefault, "UIA AcceleratorKey (shortcut) of Edit details");
        Assert.AreEqual("e", edit.Properties.AccessKey.ValueOrDefault ?? "", ignoreCase: true, "UIA AccessKey of Edit details");
        Assert.IsTrue(edit.IsEnabled, "Edit details should be available on a game.");
        _session.CollapseMenu("Game");
    }

    [TestMethod]
    public void Rename_OK_UpdatesListRowAndKeepsSelection()
    {
        Game gamma = AppSession.MakeGame("Gamma Ray");
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer"), gamma]);
        SelectRow("Gamma Ray");

        PressKeyInList(VirtualKeyShort.F2);
        Window dialog = _session.WaitForDialog(DialogId);
        Find(dialog, "nameBox").Patterns.Value.Pattern.SetValue("Aardvark Quest");
        Find(dialog, "okButton").AsButton().Invoke();
        AssertEventually(
            () => _session.DialogClosed(DialogId),
            () => $"OK should close the dialog. Spoken: {Spoken()}. Other windows: {_session.DescribeOtherAppWindows()}");

        // The new name sorts first: the row moves, and the same game stays selected and focused.
        AssertEventually(
            () => _session.RowNames().SequenceEqual(["Aardvark Quest", "Alpha Strike", "Beta Racer"]),
            () => $"The list should show the new name in order; rows are: {string.Join(" | ", _session.RowNames())}.");
        AssertFocusOnGame("Aardvark Quest", "after OK");

        Game saved = SavedGame(gamma.Id);
        Assert.AreEqual("Aardvark Quest", saved.DisplayName, "The new name is saved to library.json.");
        Assert.AreEqual("Gamma Ray", saved.FolderPath, "Renaming never changes the folder.");
        Assert.AreEqual("Gamma Ray.exe", saved.Entries[0].ExeRelativePath, "Renaming keeps the program.");

        Thread.Sleep(QuietPeriod);
        Assert.HasCount(0, _session.Notifications, $"A successful save is not spoken; spoken: {Spoken()}.");
        Assert.AreEqual("Details saved", _session.StatusText, "Status bar after OK");
    }

    [TestMethod]
    public void Cancel_DiscardsChanges()
    {
        Game alpha = AppSession.MakeGame("Alpha Strike", notes: "Old notes");
        alpha.Website = "https://example.org/alpha";
        _session = AppSession.Start([alpha, AppSession.MakeGame("Beta Racer")]);
        SelectRow("Alpha Strike");
        string libraryPath = Path.Combine(_session.DataFolder, "library.json");
        string savedBefore = File.ReadAllText(libraryPath);

        Window dialog = _session.OpenDialogFromMenu("Game", "Edit details...", DialogId);
        Find(dialog, "nameBox").Patterns.Value.Pattern.SetValue("Changed Name");
        Find(dialog, "websiteBox").Patterns.Value.Pattern.SetValue("https://changed.example");
        Find(dialog, "notesBox").Patterns.Value.Pattern.SetValue("New notes");
        _session.PressKey(Find(dialog, "nameBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(DialogId), () => "Escape should close the dialog.");

        AssertFocusOnGame("Alpha Strike", "after Escape");
        CollectionAssert.AreEqual(new[] { "Alpha Strike", "Beta Racer" }, _session.RowNames(), "The rows are unchanged.");
        Assert.AreEqual(savedBefore, File.ReadAllText(libraryPath), "Cancel must not change library.json.");

        // Opened again, the dialog shows the game as it was: nothing was applied in memory either.
        // F2 after a dialog opened from the menu through UIA also proves keys reach the list again:
        // in the first run WinForms' menu mode was left on and F2 went to the menu bar (see MenuMode).
        PressKeyInList(VirtualKeyShort.F2);
        dialog = _session.WaitForDialog(DialogId);
        Assert.AreEqual("Alpha Strike", Find(dialog, "nameBox").AsTextBox().Text, "Name after Cancel");
        Assert.AreEqual("https://example.org/alpha", Find(dialog, "websiteBox").AsTextBox().Text, "Website after Cancel");
        Assert.AreEqual("Old notes", Find(dialog, "notesBox").AsTextBox().Text, "Notes after Cancel");
        _session.PressKey(Find(dialog, "nameBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(DialogId), () => "Escape should close the reopened dialog.");
        Assert.HasCount(0, _session.Notifications, $"Nothing should be spoken; spoken: {Spoken()}.");
    }

    [TestMethod]
    public void InvalidWebsite_KeepsDialogOpenAndAnnouncesError()
    {
        Game alpha = AppSession.MakeGame("Alpha Strike");
        _session = AppSession.Start([alpha]);
        SelectRow("Alpha Strike");
        string libraryPath = Path.Combine(_session.DataFolder, "library.json");
        string savedBefore = File.ReadAllText(libraryPath);

        PressKeyInList(VirtualKeyShort.F2);
        Window dialog = _session.WaitForDialog(DialogId);
        Find(dialog, "websiteBox").Patterns.Value.Pattern.SetValue("example.org");
        // Enter in the Website box (OK is the default button), as a user would. A UIA Invoke of OK
        // also sends the button a focus message from outside the app, which can arrive after the
        // refusal has moved focus back to the Website box and take it away again (seen after 1a81cd3).
        _session.PressKey(Find(dialog, "websiteBox"), VirtualKeyShort.RETURN);

        const string expected =
            "The website must be a full address that starts with http:// or https://, for example https://example.org. " +
            "Correct it, or leave it empty.";
        AssertEventually(() => _session.Notifications.Count >= 1, () => "OK with a website without http:// should announce an error.");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Exactly one message; spoken: {Spoken()}.");
        Assert.AreEqual(expected, _session.Notifications[0], "Spoken error");
        Assert.IsFalse(_session.DialogClosed(DialogId), "The dialog must stay open so the website can be corrected.");
        _session.AssertFocusWithin(
            () => Find(dialog, "websiteBox"), "website box", "After the error, focus should be on the Website box.");
        Assert.AreEqual(savedBefore, File.ReadAllText(libraryPath), "Nothing is saved while the website is wrong.");

        // Corrected, OK closes and saves.
        Find(dialog, "websiteBox").Patterns.Value.Pattern.SetValue("https://example.org/alpha");
        Find(dialog, "okButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed(DialogId), () => $"OK with a valid website should close; spoken: {Spoken()}.");
        Assert.AreEqual("https://example.org/alpha", SavedGame(alpha.Id).Website, "The corrected website is saved.");
        AssertFocusOnGame("Alpha Strike", "after OK");
        Assert.HasCount(1, _session.Notifications, $"Only the first OK spoke; spoken: {Spoken()}.");
    }

    [TestMethod]
    public void AddExtraEntry_AppearsInOtherWaysToStart()
    {
        Game puerto = AppSession.MakeGame("Puerto Bravo", confirmed: true);
        puerto.Entries = [new LaunchEntry("Puerto Bravo", "PuertoBravo.exe")];
        puerto.CandidateExes = ["PuertoBravo.exe", "Editor.exe"];
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), puerto]);
        SelectRow("Puerto Bravo");

        PressKeyInList(VirtualKeyShort.F2);
        Window dialog = _session.WaitForDialog(DialogId);
        ListBox entries = Find(dialog, "entriesList").AsListBox();
        CollectionAssert.AreEqual(new[] { "None" }, entries.Items.Select(i => i.Name).ToArray(), "No other ways to start yet");
        // Commands are never disabled: on the None row they explain themselves (see NoneRows_CommandsExplainThemselves).
        Assert.IsTrue(Find(dialog, "renameEntryButton").IsEnabled, "Rename stays available on the None row.");
        Assert.IsTrue(Find(dialog, "removeEntryButton").IsEnabled, "Remove stays available on the None row.");

        // Add opens the second dialog (queued, so this Invoke returns at once).
        Find(dialog, "addEntryButton").AsButton().Invoke();
        Window add = _session.WaitForDialog(EntryDialogId);
        Assert.AreEqual("Add a way to start Puerto Bravo", add.Title, "Add dialog title");
        _session.AssertFocusWithin(() => Find(add, "entryNameBox"), "entry name box", "The Add dialog should open on its Name box.");
        Find(add, "entryNameBox").Patterns.Value.Pattern.SetValue("Puerto Bravo: editor");
        Find(add, "argumentsBox").Patterns.Value.Pattern.SetValue("-mods");
        AutomationElement program = Find(add, "entryProgramBox");
        _session.FocusByUia(program, "program box");
        _session.PressKey(program, VirtualKeyShort.END); // The last program: Editor.exe.
        Find(add, "okButton").AsButton().Invoke();
        AssertEventually(
            () => _session.DialogClosed(EntryDialogId),
            () => $"OK in the Add dialog should close it. Spoken: {Spoken()}. Other windows: {_session.DescribeOtherAppWindows()}");
        Assert.HasCount(0, _session.Notifications, $"A complete entry gives no error; spoken: {Spoken()}.");

        AssertEventually(
            () => entries.Items.Select(i => i.Name).SequenceEqual(["Puerto Bravo: editor"]),
            () => $"The new way to start should be listed; rows: {string.Join(" | ", entries.Items.Select(i => i.Name))}.");
        Assert.AreEqual("Puerto Bravo: editor", entries.SelectedItem?.Name, "The new entry is selected.");
        _session.AssertFocusWithin(() => Find(dialog, "entriesList"), "entries list", "After Add, focus should be on the new entry.");

        Find(dialog, "okButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed(DialogId), () => $"OK should close Edit details; spoken: {Spoken()}.");
        AssertFocusOnGame("Puerto Bravo", "after OK");

        // Editor.exe is now used by the new entry, so it is listed once, by the entry's name.
        AutomationElement otherWays = _session.ExpandMenu("Game").Single(i => i.Name == "Other ways to start");
        Assert.IsTrue(otherWays.IsEnabled, "Other ways to start should be available now.");
        CollectionAssert.AreEqual(
            new[] { "Puerto Bravo: editor" },
            _session.ExpandSubmenu(otherWays).Select(w => w.Name).ToArray(),
            "Other ways to start");
        _session.CollapseMenu("Game");

        CollectionAssert.AreEqual(
            new[] { new LaunchEntry("Puerto Bravo", "PuertoBravo.exe"), new LaunchEntry("Puerto Bravo: editor", "Editor.exe", "-mods") },
            SavedGame(puerto.Id).Entries,
            "Saved entries: the main one first, then the new one with its arguments");
    }

    [TestMethod]
    public void UseOlderVersion_SwitchesFolder()
    {
        _folder = new TestGamesFolder();
        string newExe = _folder.AddEmptyFile(@"Puerto Bravo 2.0\PuertoBravo.exe");
        string oldExe = _folder.AddEmptyFile(@"Puerto Bravo 1.0\PuertoBravo.exe");
        Game puerto = AppSession.MakeGame("Puerto Bravo", confirmed: true);
        puerto.FolderPath = "Puerto Bravo 2.0";
        puerto.DetectedVersion = "2.0";
        puerto.Entries = [new LaunchEntry("Puerto Bravo", "PuertoBravo.exe")];
        puerto.CandidateExes = ["PuertoBravo.exe"];
        puerto.OlderVersions = [new OlderVersion("Puerto Bravo 1.0", "1.0")];
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), puerto], gamesRoot: _folder.Root);
        SelectRow("Puerto Bravo");

        PressKeyInList(VirtualKeyShort.F2);
        Window dialog = _session.WaitForDialog(DialogId);
        ListBox older = Find(dialog, "olderVersionsList").AsListBox();
        CollectionAssert.AreEqual(new[] { "Puerto Bravo 1.0, version 1.0" }, older.Items.Select(i => i.Name).ToArray(), "Older versions");
        Assert.AreEqual("Puerto Bravo 1.0, version 1.0", older.SelectedItem?.Name, "The list has a selected row.");

        Find(dialog, "useVersionButton").AsButton().Invoke();

        AssertEventually(
            () => _session.Notifications.Count >= 1,
            () => $"Use this version should say which folder the game now uses. {_session.DescribeOtherAppWindows()}");
        Assert.AreEqual(
            "The game now uses the folder Puerto Bravo 1.0. Press OK to keep this.", _session.Notifications[0], "Spoken result");
        AssertEventually(
            () => older.Items.Select(i => i.Name).SequenceEqual(["Puerto Bravo 2.0, version 2.0"]),
            () => $"The former folder should now be an older version; rows: {string.Join(" | ", older.Items.Select(i => i.Name))}.");

        Find(dialog, "okButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed(DialogId), () => $"OK should close the dialog; spoken: {Spoken()}.");
        AssertFocusOnGame("Puerto Bravo", "after OK");

        Game saved = SavedGame(puerto.Id);
        Assert.AreEqual("Puerto Bravo 1.0", saved.FolderPath, "The game now uses the older folder.");
        Assert.AreEqual("1.0", saved.DetectedVersion, "Its version");
        CollectionAssert.AreEqual(new[] { new OlderVersion("Puerto Bravo 2.0", "2.0") }, saved.OlderVersions, "The former folder is kept as an older version.");
        Assert.HasCount(0, saved.DismissedFolders, "Switching versions dismisses nothing.");
        Assert.AreEqual("PuertoBravo.exe", saved.Entries[0].ExeRelativePath, "The confirmed program is found in the older folder.");
        Assert.IsTrue(saved.Confirmed, "Still confirmed");
        Assert.AreEqual(GameStatus.Ok, saved.Status, "Status");
        Assert.IsTrue(File.Exists(newExe) && File.Exists(oldExe), "No file may be moved or deleted.");

        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Only the switch was spoken; spoken: {Spoken()}.");
    }

    [TestMethod]
    public void AllFields_HaveAccessibleNames()
    {
        Game alpha = AppSession.MakeGame("Alpha Strike");
        _session = AppSession.Start([alpha]);
        SelectRow("Alpha Strike");

        PressKeyInList(VirtualKeyShort.F2);
        Window dialog = _session.WaitForDialog(DialogId);

        // Each field: control type, accessible name, and the access key UIA reports (from the label
        // before a field, or the button's own '&').
        (string Id, ControlType Type, string Name, string AccessKey)[] fields =
        [
            ("nameBox", ControlType.Edit, "Name", "Alt+N"),
            ("mainProgramBox", ControlType.ComboBox, "Main program", "Alt+M"),
            ("browseProgramButton", ControlType.Button, "Browse for program...", "Alt+B"),
            ("entriesList", ControlType.List, "Other ways to start", "Alt+O"),
            ("addEntryButton", ControlType.Button, "Add...", "Alt+A"),
            ("renameEntryButton", ControlType.Button, "Rename...", "Alt+E"),
            ("removeEntryButton", ControlType.Button, "Remove", "Alt+V"),
            ("readmeBox", ControlType.ComboBox, "Readme", "Alt+R"),
            ("browseReadmeButton", ControlType.Button, "Browse for readme...", "Alt+D"),
            ("websiteBox", ControlType.Edit, "Website", "Alt+W"),
            ("notesBox", ControlType.Edit, "Notes", "Alt+T"),
            ("olderVersionsList", ControlType.List, "Older versions", "Alt+L"),
            ("useVersionButton", ControlType.Button, "Use this version", "Alt+U"),
            ("removeVersionButton", ControlType.Button, "Remove from list", "Alt+F"),
            ("okButton", ControlType.Button, "OK", ""),
            ("cancelButton", ControlType.Button, "Cancel", ""),
        ];
        AssertFields(dialog, fields);

        // Empty lists still have a selected row for the screen reader.
        Assert.AreEqual("None", Find(dialog, "entriesList").AsListBox().SelectedItem?.Name, "Empty Other ways to start");
        Assert.AreEqual("None", Find(dialog, "olderVersionsList").AsListBox().SelectedItem?.Name, "Empty Older versions");

        // Tab visits every field in order and wraps; Tab in Notes moves on. Rename, Remove, Use this
        // version and Remove from list stay available even with empty lists (commands are never
        // disabled; they explain themselves), so Tab stops on them too.
        string[] tabOrder =
        [
            "nameBox", "mainProgramBox", "browseProgramButton", "entriesList", "addEntryButton", "renameEntryButton",
            "removeEntryButton", "readmeBox", "browseReadmeButton", "websiteBox", "notesBox", "olderVersionsList",
            "useVersionButton", "removeVersionButton", "okButton", "cancelButton", "nameBox",
        ];
        _session.AssertFocusWithin(() => Find(dialog, tabOrder[0]), tabOrder[0], "The dialog opens on the Name box.");
        for (int i = 1; i < tabOrder.Length; i++)
        {
            _session.PressKey(Find(dialog, tabOrder[i - 1]), VirtualKeyShort.TAB);
            _session.AssertFocusWithin(
                () => Find(dialog, tabOrder[i]), tabOrder[i], $"Tab from {tabOrder[i - 1]} should move to {tabOrder[i]}.");
        }

        // The Add dialog's fields.
        Find(dialog, "addEntryButton").AsButton().Invoke();
        Window add = _session.WaitForDialog(EntryDialogId);
        AssertFields(
            add,
            [
                ("entryNameBox", ControlType.Edit, "Name", "Alt+N"),
                ("entryProgramBox", ControlType.ComboBox, "Program", "Alt+P"),
                ("entryBrowseButton", ControlType.Button, "Browse...", "Alt+B"),
                ("argumentsBox", ControlType.Edit, "Arguments (optional)", "Alt+A"),
                ("workingFolderBox", ControlType.Edit, "Working folder (optional)", "Alt+W"),
                ("okButton", ControlType.Button, "OK", ""),
                ("cancelButton", ControlType.Button, "Cancel", ""),
            ]);
        _session.PressKey(Find(add, "entryNameBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(EntryDialogId), () => "Escape should close the Add dialog.");
        _session.PressKey(Find(dialog, "nameBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(DialogId), () => "Escape should close Edit details.");
        Assert.HasCount(0, _session.Notifications, $"Nothing should be spoken; spoken: {Spoken()}.");
    }

    [TestMethod]
    public void MainProgram_ArrowAwayAndBack_KeepsEntryUnconfirmed()
    {
        Game puerto = AppSession.MakeGame("Puerto Bravo", GameStatus.NeedsConfirmation);
        puerto.Entries = [new LaunchEntry("Puerto Bravo", "PuertoBravo.exe", "-fullscreen", "Data")];
        puerto.CandidateExes = ["PuertoBravo.exe", "Editor.exe"];
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), puerto]);
        SelectRow("Puerto Bravo, please confirm program");

        // Down then Up in the Main program box: a screen reader user listening to the choices.
        PressKeyInList(VirtualKeyShort.F2);
        Window dialog = _session.WaitForDialog(DialogId);
        AutomationElement program = Find(dialog, "mainProgramBox");
        Assert.AreEqual("PuertoBravo.exe", SelectedChoice(program), "The main program is selected when the dialog opens.");
        _session.FocusByUia(program, "main program box");
        _session.PressKey(program, VirtualKeyShort.DOWN);
        AssertEventually(() => SelectedChoice(program) == "Editor.exe", () => $"Down should select Editor.exe; selected: {SelectedChoice(program)}.");
        _session.PressKey(program, VirtualKeyShort.UP);
        AssertEventually(() => SelectedChoice(program) == "PuertoBravo.exe", () => $"Up should select PuertoBravo.exe again; selected: {SelectedChoice(program)}.");
        Find(dialog, "okButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed(DialogId), () => $"OK should close the dialog; spoken: {Spoken()}.");

        Game saved = SavedGame(puerto.Id);
        CollectionAssert.AreEqual(
            new[] { new LaunchEntry("Puerto Bravo", "PuertoBravo.exe", "-fullscreen", "Data") },
            saved.Entries,
            "Away and back keeps the main entry with its arguments and working folder.");
        Assert.IsFalse(saved.Confirmed, "Away and back confirms nothing.");
        Assert.AreEqual(GameStatus.NeedsConfirmation, saved.Status, "Status");
        AssertFocusOnGame("Puerto Bravo, please confirm program", "after OK");

        // Really choosing another program replaces the main entry and confirms the game.
        PressKeyInList(VirtualKeyShort.F2);
        dialog = _session.WaitForDialog(DialogId);
        program = Find(dialog, "mainProgramBox");
        _session.FocusByUia(program, "main program box");
        _session.PressKey(program, VirtualKeyShort.DOWN);
        AssertEventually(() => SelectedChoice(program) == "Editor.exe", () => $"Down should select Editor.exe; selected: {SelectedChoice(program)}.");
        Find(dialog, "okButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed(DialogId), () => $"OK should close the dialog; spoken: {Spoken()}.");

        saved = SavedGame(puerto.Id);
        CollectionAssert.AreEqual(
            new[] { new LaunchEntry("Puerto Bravo", "Editor.exe") }, saved.Entries, "Another program does not take the old one's options.");
        Assert.IsTrue(saved.Confirmed, "Choosing another program confirms it.");
        AssertEventually(
            () => _session.RowNames().Contains("Puerto Bravo"),
            () => $"The row should lose 'please confirm program'; rows are: {string.Join(" | ", _session.RowNames())}.");
        AssertFocusOnGame("Puerto Bravo", "after the second OK");

        // Reopened on the now-confirmed game, the field is plain "Main program" again.
        PressKeyInList(VirtualKeyShort.F2);
        dialog = _session.WaitForDialog(DialogId);
        Assert.AreEqual("Main program", Find(dialog, "mainProgramBox").Name, "Reopened on the confirmed game.");
        _session.PressKey(Find(dialog, "nameBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(DialogId), () => "Escape should close Edit details.");
    }

    [TestMethod]
    public void MainProgram_UnconfirmedGame_NameSaysBestGuess()
    {
        Game puerto = AppSession.MakeGame("Puerto Bravo", GameStatus.NeedsConfirmation);
        puerto.CandidateExes = ["Puerto Bravo.exe", "Editor.exe"];
        _session = AppSession.Start(
            [AppSession.MakeGame("Alpha Strike", confirmed: true), AppSession.MakeGame("Beta Racer"), puerto]);

        // Not confirmed: the preselected program is only a guess, and the name says so first.
        SelectRow("Puerto Bravo, please confirm program");
        PressKeyInList(VirtualKeyShort.F2);
        Window dialog = _session.WaitForDialog(DialogId);
        AutomationElement program = Find(dialog, "mainProgramBox");
        Assert.AreEqual("Main program, best guess, not confirmed", program.Name, "Unconfirmed game: the combo's name");
        StringAssert.Contains(program.Name, "best guess, not confirmed");
        // UIA reports the key as the label spells it ("Alt+m" here), so compare without case, as AssertFields does.
        Assert.AreEqual("Alt+M", program.Properties.AccessKey.ValueOrDefault ?? "", ignoreCase: true, "The label keeps its access key M.");
        StringAssert.Contains(Find(dialog, "mainProgramLabel").Name, "best guess, not confirmed", "The visible label says it too.");
        _session.PressKey(Find(dialog, "nameBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(DialogId), () => "Escape should close Edit details.");

        // Confirmed: plain "Main program".
        SelectRow("Alpha Strike");
        PressKeyInList(VirtualKeyShort.F2);
        dialog = _session.WaitForDialog(DialogId);
        program = Find(dialog, "mainProgramBox");
        Assert.AreEqual("Main program", program.Name, "Confirmed game: the combo's name");
        Assert.IsFalse(program.Name.Contains("best guess", StringComparison.Ordinal), "A confirmed game is not called a guess.");
        _session.PressKey(Find(dialog, "nameBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(DialogId), () => "Escape should close Edit details.");

        // Found by a scan with one program: status Ok, never Confirmed, but no guess to confirm.
        SelectRow("Beta Racer");
        PressKeyInList(VirtualKeyShort.F2);
        dialog = _session.WaitForDialog(DialogId);
        program = Find(dialog, "mainProgramBox");
        Assert.AreEqual("Main program", program.Name, "Scanned one-program game (Ok, not Confirmed): the combo's name");
        StringAssert.DoesNotMatch(program.Name, new System.Text.RegularExpressions.Regex("best guess"), "A one-program game is not called a guess.");
        _session.PressKey(Find(dialog, "nameBox"), VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(DialogId), () => "Escape should close Edit details.");
    }

    [TestMethod]
    public void Placeholder_F2AndGameMenu_SayNoGameIsSelected()
    {
        _session = AppSession.Start();
        const string row = "No games in the list yet";
        const string message = "No game is selected, because the list has no games yet.";
        AssertEventually(() => _session.SelectedRowName() == row, () => $"The placeholder row should be selected; rows: {string.Join(" | ", _session.RowNames())}.");
        Thread.Sleep(QuietPeriod);
        int before = _session.Notifications.Count;

        PressKeyInList(VirtualKeyShort.F2);
        AssertEventually(() => _session.Notifications.Count >= before + 1, () => $"F2 on the placeholder should say why nothing opens; spoken: {Spoken()}.");
        Assert.AreEqual(message, _session.Notifications[before], "Spoken after F2");
        Assert.IsTrue(_session.DialogClosed(DialogId), "No Edit details dialog may open on the placeholder.");

        // Every Game menu item stays available (arrow keys skip unavailable ones), and each says the same.
        AutomationElement[] items = _session.ExpandMenu("Game");
        string[] unavailable = items.Where(i => !i.IsEnabled).Select(i => i.Name).ToArray();
        Assert.IsEmpty(unavailable, $"No Game menu item may be unavailable on the placeholder: {string.Join(", ", unavailable)}.");
        items.Single(i => i.Name == "Edit details...").Patterns.Invoke.Pattern.Invoke();
        AssertEventually(() => _session.Notifications.Count >= before + 2, () => $"Game > Edit details on the placeholder should say why; spoken: {Spoken()}.");
        Assert.AreEqual(message, _session.Notifications[before + 1], "Spoken after Game > Edit details");

        _session.ExpandMenu("Game").Single(i => i.Name == "Other ways to start").Patterns.Invoke.Pattern.Invoke();
        AssertEventually(() => _session.Notifications.Count >= before + 3, () => $"Game > Other ways to start on the placeholder should say why; spoken: {Spoken()}.");
        Assert.AreEqual(message, _session.Notifications[before + 2], "Spoken after Game > Other ways to start");

        PressKeyInList(VirtualKeyShort.RETURN);
        AssertEventually(() => _session.Notifications.Count >= before + 4, () => $"Enter on the placeholder should say why; spoken: {Spoken()}.");
        Assert.AreEqual(message, _session.Notifications[before + 3], "Spoken after Enter");

        Thread.Sleep(QuietPeriod);
        Assert.HasCount(before + 4, _session.Notifications, $"One message per command; spoken: {Spoken()}.");
        Assert.IsTrue(_session.DialogClosed(DialogId), "No dialog may have opened.");
        AssertFocusOnGame(row, "after the commands");
    }

    [TestMethod]
    public void RenameExtraEntry_KeepsItsProgramAndArguments()
    {
        Game puerto = AppSession.MakeGame("Puerto Bravo", confirmed: true);
        puerto.Entries = [new LaunchEntry("Puerto Bravo", "PuertoBravo.exe"), new LaunchEntry("Server", @"Server\Server.exe", "-port 7777")];
        puerto.CandidateExes = ["PuertoBravo.exe", @"Server\Server.exe"];
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), puerto]);
        SelectRow("Puerto Bravo");

        PressKeyInList(VirtualKeyShort.F2);
        Window dialog = _session.WaitForDialog(DialogId);
        ListBox entries = Find(dialog, "entriesList").AsListBox();
        Assert.AreEqual("Server", entries.SelectedItem?.Name, "The extra entry is selected.");
        Assert.IsTrue(Find(dialog, "renameEntryButton").IsEnabled, "Rename is available with an entry selected.");

        Find(dialog, "renameEntryButton").AsButton().Invoke();
        Window rename = _session.WaitForDialog(EntryDialogId);
        Assert.AreEqual("Rename Server", rename.Title, "Rename dialog title");
        _session.AssertFocusWithin(() => Find(rename, "entryNameBox"), "entry name box", "The Rename dialog should open on its Name box.");
        Assert.AreEqual("Server", Find(rename, "entryNameBox").AsTextBox().Text, "The Name box shows the current name.");
        Assert.IsNull(rename.FindFirstDescendant(cf => cf.ByAutomationId("argumentsBox")), "Rename shows only the name.");
        Find(rename, "entryNameBox").Patterns.Value.Pattern.SetValue("Dedicated server");
        Find(rename, "okButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed(EntryDialogId), () => $"OK should close the Rename dialog; spoken: {Spoken()}.");

        AssertEventually(
            () => entries.Items.Select(i => i.Name).SequenceEqual(["Dedicated server"]),
            () => $"The new name should be listed; rows: {string.Join(" | ", entries.Items.Select(i => i.Name))}.");
        Assert.AreEqual("Dedicated server", entries.SelectedItem?.Name, "The renamed entry stays selected.");
        _session.AssertFocusWithin(() => Find(dialog, "entriesList"), "entries list", "After Rename, focus should be on the entry.");

        Find(dialog, "okButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed(DialogId), () => $"OK should close Edit details; spoken: {Spoken()}.");
        CollectionAssert.AreEqual(
            new[] { new LaunchEntry("Puerto Bravo", "PuertoBravo.exe"), new LaunchEntry("Dedicated server", @"Server\Server.exe", "-port 7777") },
            SavedGame(puerto.Id).Entries,
            "Saved entries: the renamed one keeps its program and arguments.");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(0, _session.Notifications, $"Nothing should be spoken; spoken: {Spoken()}.");
    }

    [TestMethod]
    public void RemoveExtraEntry_SaysSoAndSavesWithoutIt()
    {
        Game puerto = AppSession.MakeGame("Puerto Bravo", confirmed: true);
        puerto.Entries =
        [
            new LaunchEntry("Puerto Bravo", "PuertoBravo.exe"),
            new LaunchEntry("Server", @"Server\Server.exe"),
            new LaunchEntry("Editor", "Editor.exe"),
        ];
        puerto.CandidateExes = ["PuertoBravo.exe", @"Server\Server.exe", "Editor.exe"];
        _session = AppSession.Start([puerto]);
        SelectRow("Puerto Bravo");

        PressKeyInList(VirtualKeyShort.F2);
        Window dialog = _session.WaitForDialog(DialogId);
        ListBox entries = Find(dialog, "entriesList").AsListBox();
        CollectionAssert.AreEqual(new[] { "Server", "Editor" }, entries.Items.Select(i => i.Name).ToArray(), "Other ways to start");
        entries.Items.Single(i => i.Name == "Editor").Select();
        AssertEventually(() => entries.SelectedItem?.Name == "Editor", () => "Selecting Editor did not take.");

        Find(dialog, "removeEntryButton").AsButton().Invoke();
        AssertEventually(() => _session.Notifications.Count >= 1, () => "Remove should say what was removed.");
        Assert.AreEqual("Editor was removed.", _session.Notifications[0], "Spoken after Remove");
        AssertEventually(
            () => entries.Items.Select(i => i.Name).SequenceEqual(["Server"]),
            () => $"Only Server should be left; rows: {string.Join(" | ", entries.Items.Select(i => i.Name))}.");
        Assert.IsNotNull(entries.SelectedItem, "The list keeps a selected row.");
        Assert.IsFalse(_session.DialogClosed(DialogId), "Remove does not close the dialog.");

        Find(dialog, "okButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed(DialogId), () => $"OK should close Edit details; spoken: {Spoken()}.");
        CollectionAssert.AreEqual(
            new[] { new LaunchEntry("Puerto Bravo", "PuertoBravo.exe"), new LaunchEntry("Server", @"Server\Server.exe") },
            SavedGame(puerto.Id).Entries,
            "Saved entries without Editor");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Only the removal was spoken; spoken: {Spoken()}.");
    }

    [TestMethod]
    public void RemoveOlderVersion_DismissesItAndTouchesNoFiles()
    {
        _folder = new TestGamesFolder();
        string newExe = _folder.AddEmptyFile(@"Puerto Bravo 2.0\PuertoBravo.exe");
        string oldExe = _folder.AddEmptyFile(@"Puerto Bravo 1.0\PuertoBravo.exe");
        Game puerto = AppSession.MakeGame("Puerto Bravo");
        puerto.FolderPath = "Puerto Bravo 2.0";
        puerto.DetectedVersion = "2.0";
        puerto.Entries = [new LaunchEntry("Puerto Bravo", "PuertoBravo.exe")];
        puerto.CandidateExes = ["PuertoBravo.exe"];
        puerto.OlderVersions = [new OlderVersion("Puerto Bravo 1.0", "1.0")];
        _session = AppSession.Start([puerto], gamesRoot: _folder.Root);
        SelectRow("Puerto Bravo");

        PressKeyInList(VirtualKeyShort.F2);
        Window dialog = _session.WaitForDialog(DialogId);
        ListBox older = Find(dialog, "olderVersionsList").AsListBox();
        Assert.AreEqual("Puerto Bravo 1.0, version 1.0", older.SelectedItem?.Name, "The older version is selected.");

        Find(dialog, "removeVersionButton").AsButton().Invoke();
        AssertEventually(() => _session.Notifications.Count >= 1, () => "Remove from list should say what it did.");
        Assert.AreEqual(
            "Puerto Bravo 1.0 was taken off the list. Its folder and files were not touched.",
            _session.Notifications[0],
            "Spoken after Remove from list");
        AssertEventually(
            () => older.Items.Select(i => i.Name).SequenceEqual(["None"]),
            () => $"The list should show None; rows: {string.Join(" | ", older.Items.Select(i => i.Name))}.");
        Assert.AreEqual("None", older.SelectedItem?.Name, "The empty list keeps a selected row.");
        Assert.IsTrue(Find(dialog, "removeVersionButton").IsEnabled, "Remove from list stays available on the None row.");

        Find(dialog, "okButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed(DialogId), () => $"OK should close Edit details; spoken: {Spoken()}.");
        AssertFocusOnGame("Puerto Bravo", "after OK");

        Game saved = SavedGame(puerto.Id);
        CollectionAssert.AreEqual(new[] { "Puerto Bravo 1.0" }, saved.DismissedFolders, "The folder is dismissed, so rescans do not bring it back.");
        Assert.HasCount(0, saved.OlderVersions, "Older versions after OK");
        Assert.AreEqual("Puerto Bravo 2.0", saved.FolderPath, "The game keeps its folder.");
        Assert.IsTrue(File.Exists(newExe) && File.Exists(oldExe), "No file may be moved or deleted.");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Only the removal was spoken; spoken: {Spoken()}.");
    }

    [TestMethod]
    public void NoneRows_CommandsExplainThemselves()
    {
        Game puerto = AppSession.MakeGame("Puerto Bravo", confirmed: true);
        puerto.Entries = [new LaunchEntry("Puerto Bravo", "PuertoBravo.exe")];
        puerto.CandidateExes = ["PuertoBravo.exe"];
        _session = AppSession.Start([puerto]);
        SelectRow("Puerto Bravo");

        PressKeyInList(VirtualKeyShort.F2);
        Window dialog = _session.WaitForDialog(DialogId);
        Assert.AreEqual("None", Find(dialog, "entriesList").AsListBox().SelectedItem?.Name, "Empty Other ways to start");
        Assert.AreEqual("None", Find(dialog, "olderVersionsList").AsListBox().SelectedItem?.Name, "Empty Older versions");

        (string Button, string Message)[] commands =
        [
            ("renameEntryButton", "There are no other ways to start."),
            ("removeEntryButton", "There are no other ways to start."),
            ("useVersionButton", "There are no older versions."),
            ("removeVersionButton", "There are no older versions."),
        ];
        for (int i = 0; i < commands.Length; i++)
        {
            (string button, string message) = commands[i];
            AutomationElement element = Find(dialog, button);
            Assert.IsTrue(element.IsEnabled, $"{button} should stay available on the None row.");
            element.AsButton().Invoke();
            int expected = i + 1;
            AssertEventually(
                () => _session.Notifications.Count >= expected,
                () => $"{button} on the None row should say why it did nothing; spoken: {Spoken()}.");
            Assert.AreEqual(message, _session.Notifications[i], $"Spoken after {button}");
            _session.AssertFocusWithin(() => Find(dialog, button), button, $"Focus should stay on {button}.");
        }

        Thread.Sleep(QuietPeriod);
        Assert.HasCount(commands.Length, _session.Notifications, $"One message per command; spoken: {Spoken()}.");
        Assert.IsTrue(_session.DialogClosed(EntryDialogId), "Rename on the None row must not open the Rename dialog.");
        Assert.IsFalse(_session.DialogClosed(DialogId), "Edit details stays open.");
        CollectionAssert.AreEqual(
            new[] { "None" }, Find(dialog, "entriesList").AsListBox().Items.Select(i => i.Name).ToArray(), "Other ways to start unchanged");

        Find(dialog, "cancelButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed(DialogId), () => "Cancel should close Edit details.");
        AssertFocusOnGame("Puerto Bravo", "after Cancel");
    }

    // Helpers.

    /// <summary>
    /// The text of a combo box's selected choice: through the Selection pattern, or its Value pattern
    /// when the provider has no selection to give.
    /// </summary>
    private static string? SelectedChoice(AutomationElement comboBox)
    {
        string? selected = comboBox.AsComboBox().SelectedItem?.Name;
        return !string.IsNullOrEmpty(selected) ? selected : comboBox.Patterns.Value.PatternOrDefault?.Value.ValueOrDefault;
    }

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

        // No other named-by-id control of the dialog may be left without a name.
        foreach (AutomationElement element in dialog.FindAllDescendants())
        {
            string id = element.Properties.AutomationId.ValueOrDefault ?? "";
            ControlType type = element.Properties.ControlType.ValueOrDefault;
            if (id.Length > 0 && type is ControlType.Edit or ControlType.ComboBox or ControlType.List or ControlType.Button
                && string.IsNullOrWhiteSpace(element.Name))
            {
                problems.Add($"{id} ({type}): no accessible name");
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

    private Game SavedGame(Guid id)
    {
        LoadResult<Library> saved = new LibraryStore(_session!.DataFolder).LoadLibrary();
        Assert.IsNull(saved.Problem, "The saved library should load cleanly.");
        return saved.Value.Games.Single(g => g.Id == id);
    }

    private static AutomationElement Find(Window dialog, string automationId) =>
        dialog.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
        ?? throw new AssertFailedException($"'{automationId}' was not found in the dialog '{dialog.Title}'.");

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
}
