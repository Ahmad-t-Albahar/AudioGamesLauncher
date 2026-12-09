using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.WindowsAPI;
using GamesLauncher.Core.Model;

namespace GamesLauncher.UiTests;

/// <summary>
/// The rest of the game commands (Open readme, Other documents, Open website, Open game folder,
/// Remove from list), Library > Remove missing games, the list's context menu, and the Help menu
/// (Keyboard shortcuts, About) and Ctrl+M, Repeat last message, which has no menu item. Readmes, websites and folders are never really opened:
/// the shell would hand them to a program on the owner's real desktop. Sessions that open something
/// start the app with its test starter (GAMESLAUNCHER_TEST_STARTER_LOG), which logs each start
/// instead. Driven only through UIA patterns and keys posted to the app's own windows.
/// Run only through tools/HiddenDesktopRunner.
/// Expected texts are written out here, not taken from the app, so the tests check what the user hears.
/// </summary>
[TestClass]
public sealed class GameCommandsTests
{
    /// <summary>Long enough for a start or a notification that should not come to have happened.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(1500);

    private const string RemoveTitle = "Remove from list";
    private const string EditDialogId = "editDetailsDialog";
    private const string ShortcutsDialogId = "shortcutsDialog";

    /// <summary>The Game menu's game commands, in order; the context menu has exactly these.</summary>
    private static readonly string[] GameCommands =
    [
        "Play", "Other ways to start", "Open readme", "Other documents", "Open website", "Open game folder",
        "Edit details...", "Remove from list...",
    ];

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
    public void Delete_Confirmed_RemovesAndFocusesNext()
    {
        Game beta = AppSession.MakeGame("Beta Racer");
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), beta, AppSession.MakeGame("Gamma Ray")]);
        SelectRow("Beta Racer");

        PressKeyInList(VirtualKeyShort.DELETE);

        Window box = _session.WaitForWindowNamed(RemoveTitle);
        StringAssert.Contains(
            AppSession.WindowText(box), "Remove Beta Racer from the list? Its folder and files are not touched. A rescan adds it back.",
            "The confirmation should name the game and say its files are not touched.");
        _session.InvokeButton(box, "Yes");
        AssertEventually(() => _session.WindowNamedClosed(RemoveTitle), () => "Yes should close the confirmation.");

        AssertEventually(
            () => _session.RowNames().SequenceEqual(["Alpha Strike", "Gamma Ray"]),
            () => $"Beta Racer should be gone from the list; rows: {string.Join(" | ", _session.RowNames())}.");
        AssertFocusOnGame("Gamma Ray", "after removing a game in the middle (the next game)");
        Assert.IsFalse(SavedLibrary().Games.Any(g => g.Id == beta.Id), "The removal should be saved.");
        Assert.HasCount(2, SavedLibrary().Games, "The other games stay saved.");
        Assert.AreEqual("Beta Racer was removed from the list", _session.StatusText, "Status bar after the removal");
    }

    [TestMethod]
    public void Delete_No_KeepsGame()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")]);
        SelectRow("Beta Racer");

        PressKeyInList(VirtualKeyShort.DELETE);

        Window box = _session.WaitForWindowNamed(RemoveTitle);
        _session.InvokeButton(box, "No");
        AssertEventually(() => _session.WindowNamedClosed(RemoveTitle), () => "No should close the confirmation.");

        AssertFocusOnGame("Beta Racer", "after No");
        CollectionAssert.AreEqual(new[] { "Alpha Strike", "Beta Racer" }, _session.RowNames(), "No should keep every game.");
        Assert.HasCount(2, SavedLibrary().Games, "No should keep every game saved.");
    }

    [TestMethod]
    public void Remove_LastGame_FocusesPrevious()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer"), AppSession.MakeGame("Gamma Ray")]);
        SelectRow("Gamma Ray");

        // The menu command, this time.
        _session.InvokeMenuItem("Game", "Remove from list...");
        Window box = _session.WaitForWindowNamed(RemoveTitle);
        StringAssert.Contains(AppSession.WindowText(box), "Remove Gamma Ray from the list?", "The confirmation should name the game.");
        _session.InvokeButton(box, "Yes");
        AssertEventually(() => _session.WindowNamedClosed(RemoveTitle), () => "Yes should close the confirmation.");

        AssertEventually(
            () => _session.RowNames().SequenceEqual(["Alpha Strike", "Beta Racer"]),
            () => $"Gamma Ray should be gone; rows: {string.Join(" | ", _session.RowNames())}.");
        AssertFocusOnGame("Beta Racer", "after removing the last game (the previous game)");
    }

    [TestMethod]
    public void RemoveMissing_RemovesOnlyMissingGames()
    {
        _session = AppSession.Start(
        [
            AppSession.MakeGame("Alpha Strike"),
            AppSession.MakeGame("Beta Racer", GameStatus.Missing),
            AppSession.MakeGame("Gamma Ray", GameStatus.Missing),
        ]);
        SelectRow("Alpha Strike");

        _session.InvokeMenuItem("Library", "Remove missing games...");
        Window box = _session.WaitForWindowNamed("Remove missing games");
        StringAssert.Contains(
            AppSession.WindowText(box),
            "Remove 2 missing games from the list? Their folders were not found at the last scan. They are: Beta Racer, Gamma Ray.",
            "The confirmation should count and name the missing games.");
        _session.InvokeButton(box, "Yes");
        AssertEventually(() => _session.WindowNamedClosed("Remove missing games"), () => "Yes should close the confirmation.");

        AssertEventually(
            () => _session.RowNames().SequenceEqual(["Alpha Strike"]),
            () => $"Only Alpha Strike should be left; rows: {string.Join(" | ", _session.RowNames())}.");
        AssertEventually(
            () => _session.Notifications.Contains("2 missing games were removed from the list"),
            () => $"The removal should be spoken; spoken: {Spoken()}.");
        AssertFocusOnGame("Alpha Strike", "after removing the missing games");
        Assert.HasCount(1, SavedLibrary().Games, "The removal should be saved.");
    }

    [TestMethod]
    public void CtrlR_NoReadme_Announces()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")], fakeStarter: true);
        SelectRow("Beta Racer");

        PressChordInList(VirtualKeyShort.KEY_R, ctrl: true);

        AssertEventually(
            () => _session.Notifications.Contains("Beta Racer has no readme. You can choose one in Edit details, with F2."),
            () => $"Ctrl+R on a game with no readme should say so; spoken: {Spoken()}. Key logs: {_session.AppKeyLog} and {_session.TestKeyLog}");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(0, _session.StarterLog, "Nothing should be opened.");
        AssertFocusOnGame("Beta Racer", "after Ctrl+R");
    }

    [TestMethod]
    public void CtrlR_Readme_OpensItFromTheGameFolder()
    {
        _folder = new TestGamesFolder();
        string readme = _folder.AddEmptyFile(@"Alpha Strike\readme.txt");
        Game alpha = AppSession.MakeGame("Alpha Strike");
        alpha.ReadmeRelativePath = "readme.txt";
        _session = AppSession.Start([alpha], gamesRoot: _folder.Root, fakeStarter: true);
        SelectRow("Alpha Strike");

        PressChordInList(VirtualKeyShort.KEY_R, ctrl: true);

        LoggedStart start = WaitForStarts(1, "Ctrl+R should open the readme")[0];
        Assert.IsTrue(start.UseShellExecute, "Documents are opened through the shell.");
        Assert.IsTrue(
            SamePath(start.FileName, readme) || start.Arguments.Contains(readme, StringComparison.OrdinalIgnoreCase),
            $"The readme's full path should be opened (directly, or as Notepad's argument); logged: {start}.");
        AssertFocusOnGame("Alpha Strike", "after Ctrl+R");
        Assert.AreEqual("Opened the readme of Alpha Strike", _session.StatusText, "Status bar after opening the readme");
    }

    [TestMethod]
    public void OtherDocuments_ListsAndOpens()
    {
        _folder = new TestGamesFolder();
        _folder.AddEmptyFile(@"Alpha Strike\readme.txt");
        string manual = _folder.AddEmptyFile(@"Alpha Strike\docs\manual.html");
        Game alpha = AppSession.MakeGame("Alpha Strike");
        alpha.ReadmeRelativePath = "readme.txt";
        alpha.OtherDocuments = [@"docs\manual.html", "readme.txt"];
        _session = AppSession.Start([alpha], gamesRoot: _folder.Root, fakeStarter: true);
        SelectRow("Alpha Strike");

        AutomationElement otherDocuments = _session.ExpandMenu("Game").Single(i => i.Name == "Other documents");
        AutomationElement[] documents = _session.ExpandSubmenu(otherDocuments);
        CollectionAssert.AreEqual(
            new[] { @"docs\manual.html" }, documents.Select(d => d.Name).ToArray(), "Other documents lists every document but the readme.");
        documents[0].Patterns.Invoke.Pattern.Invoke();

        LoggedStart start = WaitForStarts(1, "Choosing a document should open it")[0];
        Assert.IsTrue(
            SamePath(start.FileName, manual) || start.Arguments.Contains(manual, StringComparison.OrdinalIgnoreCase),
            $"The document's full path should be opened; logged: {start}.");
        AssertFocusOnGame("Alpha Strike", "after opening a document");
    }

    [TestMethod]
    public void CtrlW_Website_OpensTheAddress()
    {
        Game alpha = AppSession.MakeGame("Alpha Strike");
        alpha.Website = "https://example.org/alpha";
        _session = AppSession.Start([alpha], fakeStarter: true);
        SelectRow("Alpha Strike");

        PressChordInList(VirtualKeyShort.KEY_W, ctrl: true);

        LoggedStart start = WaitForStarts(1, "Ctrl+W should open the website")[0];
        Assert.AreEqual("https://example.org/alpha", start.FileName, "The website's address is opened through the shell.");
        Assert.IsTrue(start.UseShellExecute, "Websites are opened through the shell.");
        AssertFocusOnGame("Alpha Strike", "after Ctrl+W");
    }

    [TestMethod]
    public void CtrlW_NoWebsite_OffersEditDetails()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")], fakeStarter: true);
        SelectRow("Alpha Strike");

        PressChordInList(VirtualKeyShort.KEY_W, ctrl: true);

        Window box = _session.WaitForWindowNamed("No website");
        StringAssert.Contains(
            AppSession.WindowText(box), "Alpha Strike has no website. Do you want to add one in Edit details?", "The offer names the game.");
        _session.InvokeButton(box, "Yes");

        Window edit = _session.WaitForDialog(EditDialogId);
        Assert.AreEqual("Edit details of Alpha Strike", edit.Title, "Yes should open Edit details for the same game.");
        AutomationElement name = edit.FindFirstDescendant(cf => cf.ByAutomationId("nameBox"))
            ?? throw new AssertFailedException("Edit details has no Name box.");
        _session.PressKey(name, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(EditDialogId), () => "Escape should close Edit details.");
        AssertFocusOnGame("Alpha Strike", "after Edit details closed");
        Assert.HasCount(0, _session.StarterLog, "Nothing should be opened.");
    }

    [TestMethod]
    public void CtrlO_OpensTheGameFolder()
    {
        _folder = new TestGamesFolder();
        _folder.AddEmptyFile(@"Alpha Strike\AlphaStrike.exe");
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")], gamesRoot: _folder.Root, fakeStarter: true);
        SelectRow("Alpha Strike");

        PressChordInList(VirtualKeyShort.KEY_O, ctrl: true);

        LoggedStart start = WaitForStarts(1, "Ctrl+O should open the game folder")[0];
        Assert.IsTrue(SamePath(start.FileName, Path.Combine(_folder.Root, "Alpha Strike")), $"The game's folder should be opened; logged: {start}.");
        Assert.IsTrue(start.UseShellExecute, "Folders are opened through the shell.");
        AssertFocusOnGame("Alpha Strike", "after Ctrl+O");
    }

    [TestMethod]
    public void ContextMenu_MatchesGameMenu()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")]);
        SelectRow("Beta Racer");

        AutomationElement[] gameMenu = _session.ExpandMenu("Game");
        (string Name, string Key)[] expected = gameMenu
            .Where(i => i.Name != "Exit")
            .Select(i => (i.Name, i.Properties.AcceleratorKey.ValueOrDefault ?? ""))
            .ToArray();
        _session.CollapseMenu("Game");
        CollectionAssert.AreEqual(GameCommands, expected.Select(e => e.Name).ToArray(), "Game menu commands, in order");
        CollectionAssert.AreEqual(
            new[] { "Enter", "", "Ctrl+R", "", "Ctrl+W", "Ctrl+O", "F2", "Delete" },
            expected.Select(e => e.Key).ToArray(),
            "UIA AcceleratorKey (shortcut) of each Game menu command");
        AssertEventually(() => _session.NoMenuOpen(), () => "The Game menu should close.");

        // The Applications key.
        PressKeyInList(VirtualKeyShort.APPS);
        (AutomationElement menu, AutomationElement[] items) = _session.WaitForContextMenu();
        AssertSameCommands(expected, items, "the Applications key");
        AssertIsGameContextMenu(menu, "the Applications key");
        // To the menu's own window when UIA gives one; otherwise to the list, whose keys WinForms
        // passes to the open menu.
        _session.PressKey(menu.Properties.NativeWindowHandle.ValueOrDefault != IntPtr.Zero ? menu : _session.GamesList, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.NoMenuOpen(), () => "Escape should close the context menu.");
        AssertFocusOnGame("Beta Racer", "after Escape in the context menu");

        // Shift+F10, and a command from it works on the selected game.
        PressChordInList(VirtualKeyShort.F10, shift: true);
        (menu, items) = _session.WaitForContextMenu();
        AssertSameCommands(expected, items, "Shift+F10");
        AssertIsGameContextMenu(menu, "Shift+F10");
        items.Single(i => i.Name == "Edit details...").Patterns.Invoke.Pattern.Invoke();
        Window edit = _session.WaitForDialog(EditDialogId);
        Assert.AreEqual("Edit details of Beta Racer", edit.Title, "The context menu's Edit details should edit the selected game.");
        AutomationElement name = edit.FindFirstDescendant(cf => cf.ByAutomationId("nameBox"))
            ?? throw new AssertFailedException("Edit details has no Name box.");
        _session.PressKey(name, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(EditDialogId), () => "Escape should close Edit details.");
        AssertFocusOnGame("Beta Racer", "after Edit details from the context menu");
    }

    /// <summary>
    /// Shift+F10 as a real keyboard sends it: WM_SYSKEYDOWN and WM_SYSKEYUP for F10 (with Shift held
    /// through the chord hook). It must open the context menu, and must not also start the menu bar
    /// (F10 alone does that, at its key-up): after Escape, a posted Down arrow still moves in the list.
    /// </summary>
    [TestMethod]
    public void ContextMenu_ShiftF10AsSystemKey_OpensMenuNotMenuBar()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")]);
        SelectRow("Alpha Strike");

        FocusList("Shift+F10");
        _session.PressChord(_session.GamesList, VirtualKeyShort.F10, shift: true, systemKey: true);

        (AutomationElement menu, AutomationElement[] items) = _session.WaitForContextMenu();
        CollectionAssert.AreEqual(GameCommands, items.Select(i => i.Name).ToArray(), "Shift+F10 should open the game commands menu.");
        AssertIsGameContextMenu(menu, "Shift+F10, the first menu opened in this session");
        Thread.Sleep(QuietPeriod); // Time for a menu bar activation at the key-up, if there were one.
        foreach (string name in new[] { "Game", "Library", "Settings", "Help" })
        {
            Assert.AreEqual(
                ExpandCollapseState.Collapsed,
                _session.TopMenu(name).Patterns.ExpandCollapse.Pattern.ExpandCollapseState.ValueOrDefault,
                $"The '{name}' menu of the menu bar should stay closed after Shift+F10.");
        }

        _session.PressKey(menu.Properties.NativeWindowHandle.ValueOrDefault != IntPtr.Zero ? menu : _session.GamesList, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.NoMenuOpen(), () => "Escape should close the context menu.");
        AssertFocusOnGame("Alpha Strike", "after Escape in the context menu");

        // Were the menu bar in menu mode, this Down arrow would go to it, not to the list.
        _session.PressKey(_session.GamesList, VirtualKeyShort.DOWN);
        AssertEventually(
            () => _session.SelectedRowName() == "Beta Racer",
            () => $"A Down arrow after Shift+F10 and Escape should move to the next game; selected is '{_session.SelectedRowName()}'. " +
                $"Key logs: {_session.AppKeyLog} and {_session.TestKeyLog}");
        AssertEventually(() => _session.NoMenuOpen(), () => "No menu should open from the Down arrow.");
        AssertFocusOnGame("Beta Racer", "after the Down arrow");
    }

    /// <summary>
    /// The Applications key as the first menu of a fresh session (no Game menu opened through UIA
    /// before). Observed (Task 16): such a first popup is missing from the UIA tree walk but is reached
    /// through UIA by its window handle, for both keys, so the tests look by handle too; this test keeps
    /// that case covered for the Applications key.
    /// </summary>
    [TestMethod]
    public void ContextMenu_AppsKeyFirstInSession_ReachableByHandle()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")]);
        SelectRow("Alpha Strike");

        PressKeyInList(VirtualKeyShort.APPS);
        (AutomationElement menu, AutomationElement[] items) = _session.WaitForContextMenu();
        CollectionAssert.AreEqual(GameCommands, items.Select(i => i.Name).ToArray(), "The Applications key should open the game commands menu.");
        AssertIsGameContextMenu(menu, "the Applications key, the first menu opened in this session");
        _session.PressKey(menu.Properties.NativeWindowHandle.ValueOrDefault != IntPtr.Zero ? menu : _session.GamesList, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.NoMenuOpen(), () => "Escape should close the context menu.");
        AssertFocusOnGame("Alpha Strike", "after Escape in the context menu");
    }

    /// <summary>
    /// The Applications key and Shift+F10 each open the game commands menu exactly once: the app writes
    /// one "ShowGameContextMenu: " line to its key log each time it opens it (the "300 ms later" check
    /// line has no colon there, so it is not counted).
    /// </summary>
    [TestMethod]
    public void ContextMenu_AppsKeyAndShiftF10_EachOpenItOnce()
    {
        const string Opened = "ShowGameContextMenu: ";
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")]);
        SelectRow("Alpha Strike");
        Assert.AreEqual(0, _session.AppKeyLogLines(Opened), "No menu should be opened before a key is pressed.");

        PressKeyInList(VirtualKeyShort.APPS);
        (AutomationElement menu, _) = _session.WaitForContextMenu();
        Thread.Sleep(QuietPeriod); // Time for a second opening, if there were one.
        Assert.AreEqual(1, _session.AppKeyLogLines(Opened), $"The Applications key should open the menu once. Key log: {_session.AppKeyLog}");
        _session.PressKey(menu.Properties.NativeWindowHandle.ValueOrDefault != IntPtr.Zero ? menu : _session.GamesList, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.NoMenuOpen(), () => "Escape should close the menu opened with the Applications key.");

        FocusList("Shift+F10");
        _session.PressChord(_session.GamesList, VirtualKeyShort.F10, shift: true, systemKey: true);
        (menu, _) = _session.WaitForContextMenu();
        Thread.Sleep(QuietPeriod);
        Assert.AreEqual(2, _session.AppKeyLogLines(Opened), $"Shift+F10 should open the menu once. Key log: {_session.AppKeyLog}");
        _session.PressKey(menu.Properties.NativeWindowHandle.ValueOrDefault != IntPtr.Zero ? menu : _session.GamesList, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.NoMenuOpen(), () => "Escape should close the menu opened with Shift+F10.");
        AssertFocusOnGame("Alpha Strike", "after Escape in the context menu");
    }

    /// <summary>
    /// Shift+F10 while a menu bar menu is open belongs to the menu bar: the app's Shift+F10 filter must
    /// not take it and open the game commands menu on top.
    /// </summary>
    [TestMethod]
    public void ContextMenu_ShiftF10WhileGameMenuOpen_OpensNoContextMenu()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")]);
        SelectRow("Alpha Strike");

        _session.ExpandMenu("Game");
        _session.PressChord(_session.GamesList, VirtualKeyShort.F10, shift: true, systemKey: true);
        Thread.Sleep(QuietPeriod); // Time for the context menu to open, if it wrongly did.

        Assert.IsFalse(_session.GameContextMenuOpen(), $"Shift+F10 with the Game menu open should not open the game commands menu. Key log: {_session.AppKeyLog}");
        Assert.AreEqual(0, _session.AppKeyLogLines("ShowGameContextMenu: "), $"The app should not have opened the game commands menu. Key log: {_session.AppKeyLog}");
        StringAssert.Contains(
            _session.ReadAppKeyLog(), "menu mode=", "The app key log should be written (key state lines), or this test proves nothing.");

        _session.CollapseMenu("Game");
        _session.PressKey(_session.GamesList, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.NoMenuOpen(), () => "No menu should stay open after collapsing the Game menu and Escape.");
    }

    /// <summary>
    /// The menu found is the game commands menu: its UIA name and AutomationId. Whether it was found in
    /// the UIA tree or only by its window handle is written to the test log (a known quirk: the first
    /// popup of a session may be missing from the tree walk), never silently ignored.
    /// </summary>
    private void AssertIsGameContextMenu(AutomationElement menu, string how)
    {
        _session!.Log($"context menu opened with {how}: found {(_session.ContextMenuFoundInTree ? "in the UIA tree" : "only by its window handle")}");
        Assert.AreEqual(ControlType.Menu, menu.ControlType, $"The menu opened with {how}: UIA control type");
        Assert.AreEqual("Game commands", menu.Name, $"The menu opened with {how}: UIA name");
        Assert.AreEqual("gameContextMenu", menu.Properties.AutomationId.ValueOrDefault, $"The menu opened with {how}: AutomationId");
    }

    [TestMethod]
    public void ShortcutsDialog_ListsAllMenuShortcuts()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")]);
        SelectRow("Alpha Strike");

        // Every shortcut a menu shows, read from UIA, plus the menus' own access keys.
        var keys = new List<string>();
        foreach (string menuName in new[] { "Game", "Library", "Settings", "Help" })
        {
            keys.Add(_session.TopMenu(menuName).Properties.AccessKey.ValueOrDefault ?? "");
            keys.AddRange(_session.ExpandMenu(menuName)
                .Select(i => i.Properties.AcceleratorKey.ValueOrDefault ?? "")
                .Where(k => k.Length > 0));
            _session.CollapseMenu(menuName);
        }

        foreach (string key in new[] { "Enter", "F2", "Ctrl+R", "Ctrl+W", "Ctrl+O", "Delete", "Alt+F4", "F5" })
        {
            CollectionAssert.Contains(keys, key, $"A menu should show the shortcut {key}.");
        }

        // Owner's ruling after check 07: Ctrl+M is a key only, listed in Keyboard shortcuts, not a menu item.
        CollectionAssert.DoesNotContain(keys, "Ctrl+M", "No menu should have a Repeat last message item.");

        AutomationElement[] help = _session.ExpandMenu("Help");
        CollectionAssert.AreEqual(
            new[] { "Keyboard shortcuts...", "About Audio Games Launcher..." },
            help.Select(i => i.Name).ToArray(),
            "Help menu items");
        _session.CollapseMenu("Help");

        Window dialog = _session.OpenDialogFromMenu("Help", "Keyboard shortcuts...", ShortcutsDialogId);
        Assert.AreEqual("Keyboard shortcuts", dialog.Title, "Dialog title");
        AutomationElement box = dialog.FindFirstDescendant(cf => cf.ByAutomationId("shortcutsText"))
            ?? throw new AssertFailedException($"The dialog has no shortcuts text box. Its UIA tree:{Environment.NewLine}{_session.DumpTree(dialog)}");
        Assert.AreEqual(ControlType.Edit, box.ControlType, "The shortcuts are in a text box");
        Assert.AreEqual("Keyboard shortcuts", box.Name, "The text box's accessible name");
        Assert.IsTrue(box.Patterns.Value.Pattern.IsReadOnly.Value, "The text box is read-only.");
        _session.AssertFocusWithin(() => box, "shortcuts text box", "The dialog should open with focus in the text.");

        string text = box.Patterns.Value.Pattern.Value.Value;
        // UIA reports the menus' access keys in lower case ("Alt+g"; see the case-insensitive check
        // in LibraryTests.Menus_HaveExpectedItemsAndShortcuts), so keys are matched without case.
        StringAssert.Contains(text, "Ctrl+M: repeat the last message.", "The shortcuts list should name Ctrl+M, which has no menu item.");
        foreach (string key in keys.Concat(["Applications key", "Shift+F10", "Alt+F", "Escape"]).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Assert.IsTrue(
                text.Contains(key, StringComparison.OrdinalIgnoreCase),
                $"The shortcuts list should name {key} (case ignored). Text:{Environment.NewLine}{text}");
        }

        // The letter case the user reads: the menus' access keys as written in the list.
        foreach (string key in new[] { "Alt+G", "Alt+L", "Alt+S", "Alt+H" })
        {
            StringAssert.Contains(text, key + ":", $"The shortcuts list should name {key}.");
        }

        _session.PressKey(box, VirtualKeyShort.ESCAPE);
        AssertEventually(() => _session.DialogClosed(ShortcutsDialogId), () => "Escape should close the dialog.");
        AssertFocusOnGame("Alpha Strike", "after the shortcuts dialog");
    }

    [TestMethod]
    public void RepeatLastMessage_CtrlM_SpeaksItAgain()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")]);
        SelectRow("Alpha Strike");

        // A status-bar-only message: the count shown when the launcher opened.
        Assert.AreEqual("2 games shown", _session.StatusText, "Status bar at start");
        PressChordInList(VirtualKeyShort.KEY_M, ctrl: true);
        AssertEventually(
            () => _session.Notifications.Contains("2 games shown"),
            () => $"Ctrl+M should speak the last message; spoken: {Spoken()}.");

        // A spoken message is repeated too, word for word.
        _session.SetFilter("zzz");
        AssertEventually(() => _session.Notifications.Count(n => n == "No games match") == 1, () => $"The filter should say no games match; spoken: {Spoken()}.");
        _session.FocusByUia(_session.FilterBox, "filter box");
        _session.PressChord(_session.FilterBox, VirtualKeyShort.KEY_M, ctrl: true);
        AssertEventually(
            () => _session.Notifications.Count(n => n == "No games match") == 2,
            () => $"Ctrl+M in the filter box should speak the last message again; spoken: {Spoken()}.");
        _session.AssertFocusWithin(() => _session.FilterBox, "filter box", "Ctrl+M in the filter box should leave focus there.");
        Assert.AreEqual("zzz", _session.FilterBox.Text, "Ctrl+M should not type into the filter box.");
    }

    /// <summary>The context menu's commands: the same names, in order, with the same shortcut texts as the Game menu.</summary>
    private static void AssertSameCommands((string Name, string Key)[] expected, AutomationElement[] items, string how)
    {
        (string Name, string Key)[] actual = items
            .Select(i => (i.Name, i.Properties.AcceleratorKey.ValueOrDefault ?? ""))
            .ToArray();
        CollectionAssert.AreEqual(
            expected.Select(e => $"{e.Name} [{e.Key}]").ToArray(),
            actual.Select(a => $"{a.Name} [{a.Key}]").ToArray(),
            $"The context menu opened with {how} should have the Game menu's commands and shortcuts, in order.");
        string[] unavailable = items.Where(i => !i.IsEnabled).Select(i => i.Name).ToArray();
        Assert.IsEmpty(unavailable, $"No context menu item may be unavailable: {string.Join(", ", unavailable)}.");
    }

    private IReadOnlyList<LoggedStart> WaitForStarts(int count, string what)
    {
        IReadOnlyList<LoggedStart> starts = [];
        if (!AppSession.WaitUntil(() => (starts = _session!.StarterLog).Count >= count))
        {
            Assert.Fail(
                $"{what}: expected {count} logged start(s), got {starts.Count}. Spoken: {Spoken()}. " +
                $"Status bar: '{_session!.StatusText}'. Key logs: {_session.AppKeyLog} and {_session.TestKeyLog}");
        }

        Thread.Sleep(QuietPeriod);
        Assert.HasCount(count, _session!.StarterLog, $"{what}: exactly {count} start(s).");
        return starts;
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(
            Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    private Library SavedLibrary()
    {
        LoadResult<Library> saved = new LibraryStore(_session!.DataFolder).LoadLibrary();
        Assert.IsNull(saved.Problem, "The saved library should load cleanly.");
        return saved.Value;
    }

    /// <summary>Moves focus to the games list through UIA, checks Windows agrees, then posts the key to it.</summary>
    private void PressKeyInList(VirtualKeyShort key)
    {
        FocusList(key.ToString());
        _session!.PressKey(_session.GamesList, key);
    }

    /// <summary>Like <see cref="PressKeyInList"/>, for a key pressed with Ctrl or Shift.</summary>
    private void PressChordInList(VirtualKeyShort key, bool ctrl = false, bool shift = false)
    {
        FocusList(key.ToString());
        _session!.PressChord(_session.GamesList, key, ctrl, shift);
    }

    private void FocusList(string key)
    {
        _session!.FocusByUia(_session.GamesList, "games list");
        if (!AppSession.WaitUntil(() => _session.Win32FocusIsOn(_session.GamesList)))
        {
            Assert.Fail(
                $"Before {key}, Windows focus should be on the games list. {_session.DescribeWin32Focus()} " +
                $"Other windows of the app: {_session.DescribeOtherAppWindows()}");
        }
    }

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
