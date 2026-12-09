using System.Text.RegularExpressions;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.WindowsAPI;
using GamesLauncher.Core.Model;

namespace GamesLauncher.UiTests;

/// <summary>
/// The Library and Settings menus, rescanning (F5 and on open) and the Settings dialog, as UI
/// Automation (and so NVDA) sees them. Run only through tools/HiddenDesktopRunner.
/// Expected texts are written out here, not taken from the app, so the tests check what the user hears.
/// </summary>
[TestClass]
public sealed partial class LibraryTests
{
    /// <summary>Long enough for a notification that should not come to have arrived.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(700);

    /// <summary>A scan of a small folder, plus the 1.5 second startup delay for a scan on open.</summary>
    private static readonly TimeSpan ScanWait = TimeSpan.FromSeconds(15);

    private AppSession? _session;
    private GamesFolder? _folder;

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
    public void Rescan_F5_AnnouncesSummary()
    {
        _folder = new GamesFolder();
        _folder.AddFile(@"Alpha Strike\AlphaStrike.exe");
        _folder.AddFile(@"Beta Racer\BetaRacer.exe");
        _folder.AddFile(@"Beta Racer\Editor.exe"); // two programs: needs confirming
        _folder.AddFile(@"Notes Only\readme.txt"); // no program: skipped
        Game alpha = AppSession.MakeGame("Alpha Strike");
        Game gone = AppSession.MakeGame("Gone Game"); // its folder does not exist: missing after the scan
        _session = AppSession.Start([alpha, gone], gamesRoot: _folder.Root);
        SelectRow("Gone Game");

        _session.PressKey(_session.GamesList, VirtualKeyShort.F5);

        const string expected = "Found 3 games, 1 need confirming, 1 missing, 1 folders skipped.";
        if (!AppSession.WaitUntil(() => _session.Notifications.Any(IsScanSummary), ScanWait))
        {
            Assert.Fail(
                $"F5 (posted WM_KEYDOWN to the games list) should scan and announce a summary; spoken: {Spoken()}. " +
                $"Status bar: '{_session.StatusText}'.");
        }

        Thread.Sleep(QuietPeriod);
        Assert.AreEqual(expected, _session.Notifications.Single(IsScanSummary), "Spoken summary");
        Assert.AreEqual(expected, _session.Notifications[^1], $"The summary should be the last thing spoken; spoken: {Spoken()}.");
        Assert.AreEqual(expected, _session.StatusText, "The status bar should keep the summary.");
        CollectionAssert.AreEqual(
            new[] { "Alpha Strike", "Beta Racer, please confirm program", "Gone Game, missing" },
            _session.RowNames(),
            "Rows after the rescan");
        Assert.AreEqual(
            "Gone Game, missing", _session.SelectedRowName(),
            "The selected game should stay selected through the rescan (now marked missing).");
        _session.AssertFocusWithin(
            () => _session.GamesList, "games list", "The rescan should leave focus in the games list.");

        LoadResult<Library> saved = new LibraryStore(_session.DataFolder).LoadLibrary();
        Assert.IsNull(saved.Problem, "The saved library should load cleanly.");
        CollectionAssert.AreEquivalent(
            new[] { "Alpha Strike", "Beta Racer", "Gone Game" },
            saved.Value.Games.Select(g => g.DisplayName).ToArray(),
            "The rescan should be saved to library.json.");
        Assert.AreEqual(GameStatus.Missing, saved.Value.Games.Single(g => g.Id == gone.Id).Status, "Saved status of the gone game");
    }

    [TestMethod]
    public void ScanOnOpen_PicksUpNewFolder()
    {
        _folder = new GamesFolder();
        _folder.AddFile(@"Alpha Strike\AlphaStrike.exe");
        _folder.AddFile(@"Beta Racer\BetaRacer.exe"); // on disk, not yet in the library
        _session = AppSession.Start(
            [AppSession.MakeGame("Alpha Strike")],
            new Settings { ScanOnOpen = true },
            _folder.Root);

        if (!AppSession.WaitUntil(() => _session.RowNames().Contains("Beta Racer"), ScanWait))
        {
            Assert.Fail($"Scanning on open should add the new folder 'Beta Racer'; rows are: {Rows()}.");
        }

        CollectionAssert.AreEqual(new[] { "Alpha Strike", "Beta Racer" }, _session.RowNames(), "Rows after the scan on open");
        Assert.AreEqual("Alpha Strike", _session.SelectedRowName(), "The first game should stay selected.");

        const string expected = "Found 2 games, 0 need confirming, 0 missing, 0 folders skipped.";
        Assert.DoesNotContain(
            "Found", _session.StatusTextWhenListening ?? "",
            "The summary was already in the status bar when the test started listening, so it may have been missed.");
        if (!AppSession.WaitUntil(() => _session.Notifications.Count >= 1, ScanWait))
        {
            Assert.Fail($"The scan on open should be announced. Status bar: '{_session.StatusText}'.");
        }

        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Exactly one startup announcement expected; spoken: {Spoken()}.");
        Assert.AreEqual(expected, _session.Notifications[0], "Spoken summary of the scan on open");
        _session.AssertFocusWithin(
            () => _session.GamesList, "games list", "After the scan on open focus should still be in the games list.");
    }

    [TestMethod]
    public void DuringScan_FilterStillAcceptsTyping()
    {
        _folder = new GamesFolder();
        for (int i = 1; i <= 500; i++)
        {
            _folder.AddFile($@"Generated {i:D3}\Generated{i:D3}.exe");
        }

        _folder.AddFile(@"Alpha Strike\AlphaStrike.exe");
        _folder.AddFile(@"Beta Racer\BetaRacer.exe");

        // The app holds the scan open, after reading the folder, until the test releases its gate, so
        // the typing and the second F5 below certainly happen while the scan is running.
        _session = AppSession.Start(
            [AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")],
            gamesRoot: _folder.Root,
            scanGate: true);

        _session.PressKey(_session.GamesList, VirtualKeyShort.F5);
        AssertEventually(
            () => _session.Notifications.Contains("Scanning the games folder"),
            () => $"F5 should announce that scanning started; spoken: {Spoken()}.");

        _session.FocusByUia(_session.FilterBox, "filter box");
        foreach (char c in "alp")
        {
            _session.TypeChar(_session.FilterBox, c);
        }

        AssertEventually(
            () => _session.FilterBox.Text == "alp",
            () => $"Typed characters (posted WM_CHAR) should appear in the filter box during the scan; it holds '{_session.FilterBox.Text}'.");
        AssertEventually(
            () => _session.RowNames().SequenceEqual(["Alpha Strike"]),
            () => $"The filter should narrow the list during the scan; rows are: {Rows()}.");
        Assert.IsFalse(
            _session.Notifications.Any(IsScanSummary),
            $"The scan had already finished, so this did not test typing during a scan; spoken: {Spoken()}. {_session.DescribeScanGate()}");

        // A second rescan while one is running is refused, and said so.
        _session.PressKey(_session.FilterBox, VirtualKeyShort.F5);
        AssertEventually(
            () => _session.Notifications.Contains("Already scanning"),
            () => $"F5 during a scan should announce 'Already scanning'; spoken: {Spoken()}.");
        Assert.IsFalse(
            _session.Notifications.Any(IsScanSummary),
            $"The scan finished before the second F5, so 'Already scanning' was not tested during a scan; spoken: {Spoken()}. {_session.DescribeScanGate()}");

        _session.ReleaseScanGate();
        if (!AppSession.WaitUntil(() => _session.Notifications.Any(IsScanSummary), ScanWait))
        {
            Assert.Fail($"The scan should finish and announce a summary; spoken: {Spoken()}. {_session.DescribeScanGate()}");
        }

        Assert.AreEqual(
            "Found 502 games, 0 need confirming, 0 missing, 0 folders skipped.",
            _session.Notifications.Single(IsScanSummary),
            "Spoken summary");
        Assert.AreEqual("alp", _session.FilterBox.Text, "The filter text should survive the scan.");
        CollectionAssert.AreEqual(new[] { "Alpha Strike" }, _session.RowNames(), "The filter should still apply after the scan.");
        _session.AssertFocusWithin(
            () => _session.FilterBox, "filter box", "Applying the scan result must not move focus out of the filter box.");
    }

    [TestMethod]
    public void Menus_HaveExpectedItemsAndShortcuts()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")]);

        AutomationElement bar = _session.MenuBar;
        Assert.AreEqual(ControlType.MenuBar, bar.ControlType, "Menu bar control type");
        Assert.AreEqual("Menu bar", bar.Name, "Menu bar name");
        string[] menus = bar.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem)).Select(m => m.Name).ToArray();
        CollectionAssert.AreEqual(new[] { "Game", "Library", "Settings", "Help" }, menus, "Top-level menus, in order");
        foreach ((string name, string accessKey) in new[] { ("Game", "Alt+G"), ("Library", "Alt+L"), ("Settings", "Alt+S"), ("Help", "Alt+H") })
        {
            string actual = _session.TopMenu(name).Properties.AccessKey.ValueOrDefault ?? "";
            Assert.AreEqual(accessKey, actual, ignoreCase: true, $"UIA AccessKey of the '{name}' menu");
        }

        AutomationElement[] library = _session.ExpandMenu("Library");
        AssertMenuItems("Library", ["Choose games folder...", "Rescan", "Skipped folders...", "Add a game by hand...", "Remove missing games..."], library);
        AutomationElement rescan = library.Single(i => i.Name == "Rescan");
        Assert.AreEqual("F5", rescan.Properties.AcceleratorKey.ValueOrDefault, "UIA AcceleratorKey (shortcut) of Rescan");
        Assert.AreEqual("r", rescan.Properties.AccessKey.ValueOrDefault ?? "", ignoreCase: true, "UIA AccessKey of Rescan");
        Assert.AreEqual(
            "c", library[0].Properties.AccessKey.ValueOrDefault ?? "", ignoreCase: true, "UIA AccessKey of Choose games folder");
        Assert.AreEqual(
            "s", library[2].Properties.AccessKey.ValueOrDefault ?? "", ignoreCase: true, "UIA AccessKey of Skipped folders");
        Assert.AreEqual(
            "a", library[3].Properties.AccessKey.ValueOrDefault ?? "", ignoreCase: true, "UIA AccessKey of Add a game by hand");
        Assert.AreEqual(
            "m", library[4].Properties.AccessKey.ValueOrDefault ?? "", ignoreCase: true, "UIA AccessKey of Remove missing games");
        _session.CollapseMenu("Library");

        AutomationElement[] settings = _session.ExpandMenu("Settings");
        AssertMenuItems("Settings", ["Launcher settings..."], settings);
        _session.CollapseMenu("Settings");
    }

    [TestMethod]
    public void Settings_SavedAndReloaded()
    {
        // Scan on open is on, so the games' folders must exist, or the scan marks them missing.
        _folder = new GamesFolder();
        _folder.AddFile(@"Alpha Strike\AlphaStrike.exe");
        _folder.AddFile(@"Beta Racer\BetaRacer.exe");
        _session = AppSession.Start(
            [AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")],
            new Settings { ScanOnOpen = true, MinimizeAfterLaunch = false },
            _folder.Root);
        SelectRow("Beta Racer");

        // Open, check the controls, change both boxes, OK.
        Window dialog = _session.OpenDialogFromMenu("Settings", "Launcher settings...", "settingsDialog");
        Assert.AreEqual("Settings", dialog.Title, "Dialog title");
        CheckBox scanOnOpen = Find(dialog, "scanOnOpenBox").AsCheckBox();
        CheckBox minimize = Find(dialog, "minimizeAfterLaunchBox").AsCheckBox();
        Assert.AreEqual(ControlType.CheckBox, scanOnOpen.ControlType, "Scan on open control type");
        Assert.AreEqual("Scan for new games when the launcher opens", scanOnOpen.Name, "Scan on open name");
        Assert.AreEqual("Minimise the launcher after starting a game", minimize.Name, "Minimise name");
        Assert.AreEqual("OK", Find(dialog, "okButton").Name, "OK button name");
        Assert.AreEqual("Cancel", Find(dialog, "cancelButton").Name, "Cancel button name");
        Assert.AreEqual(ToggleState.On, scanOnOpen.ToggleState, "Scan on open should show the saved value (on).");
        Assert.AreEqual(ToggleState.Off, minimize.ToggleState, "Minimise should show the saved value (off).");
        _session.AssertFocusWithin(
            () => Find(dialog, "scanOnOpenBox"), "first check box", "The dialog should open with focus on its first check box.");

        scanOnOpen.Toggle();
        minimize.Toggle();
        Find(dialog, "okButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed("settingsDialog"), () => "OK should close the Settings dialog.");

        Settings saved = new LibraryStore(_session.DataFolder).LoadSettings().Value;
        Assert.IsFalse(saved.ScanOnOpen, "OK should save 'scan on open' turned off to settings.json.");
        Assert.IsTrue(saved.MinimizeAfterLaunch, "OK should save 'minimise after starting a game' turned on to settings.json.");
        AssertFocusOnGame("Beta Racer", "after OK");

        // Open again: the dialog shows the saved values. Change one, then Escape cancels.
        dialog = _session.OpenDialogFromMenu("Settings", "Launcher settings...", "settingsDialog");
        scanOnOpen = Find(dialog, "scanOnOpenBox").AsCheckBox();
        minimize = Find(dialog, "minimizeAfterLaunchBox").AsCheckBox();
        Assert.AreEqual(ToggleState.Off, scanOnOpen.ToggleState, "Reopened: scan on open should be off.");
        Assert.AreEqual(ToggleState.On, minimize.ToggleState, "Reopened: minimise should be on.");

        minimize.Toggle();
        _session.PressKey(scanOnOpen, VirtualKeyShort.ESCAPE);
        AssertEventually(
            () => _session.DialogClosed("settingsDialog"),
            () => "Escape (posted WM_KEYDOWN to the check box) should close the Settings dialog.");

        saved = new LibraryStore(_session.DataFolder).LoadSettings().Value;
        Assert.IsFalse(saved.ScanOnOpen, "Cancel should leave 'scan on open' as saved.");
        Assert.IsTrue(saved.MinimizeAfterLaunch, "Cancel should leave 'minimise' as saved, not the unsaved change.");
        AssertFocusOnGame("Beta Racer", "after Escape");
    }

    [TestMethod]
    public void Rescan_GamesFolderGone_AnnouncesErrorAndKeepsList()
    {
        // A games folder that does not exist (never created).
        string root = Path.Combine(Path.GetTempPath(), "gl-gone-" + Guid.NewGuid().ToString("N"));
        _session = AppSession.Start(
            [AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")], gamesRoot: root);
        SelectRow("Beta Racer");
        string libraryPath = Path.Combine(_session.DataFolder, "library.json");
        string savedBefore = File.ReadAllText(libraryPath);

        _session.PressKey(_session.GamesList, VirtualKeyShort.F5);

        string expected = $"The games folder {root} could not be read, so the list was not changed.";
        if (!AppSession.WaitUntil(() => _session.Notifications.Contains(expected), ScanWait))
        {
            Assert.Fail($"F5 with a missing games folder should announce '{expected}'; spoken: {Spoken()}.");
        }

        Thread.Sleep(QuietPeriod);
        Assert.AreEqual(1, _session.Notifications.Count(n => n == expected), $"The error should be spoken once; spoken: {Spoken()}.");
        Assert.AreEqual(expected, _session.Notifications[^1], $"The error should be the last thing spoken; spoken: {Spoken()}.");
        Assert.IsFalse(_session.Notifications.Any(IsScanSummary), $"No summary should be spoken; spoken: {Spoken()}.");
        CollectionAssert.AreEqual(new[] { "Alpha Strike", "Beta Racer" }, _session.RowNames(), "Rows should be unchanged.");
        AssertFocusOnGame("Beta Racer", "after the failed rescan");
        Assert.AreEqual(savedBefore, File.ReadAllText(libraryPath), "library.json should not be rewritten.");
    }

    [TestMethod]
    public void SettingsOk_SaveBlocked_AnnouncesPlainError()
    {
        _folder = new GamesFolder();
        _folder.AddFile(@"Alpha Strike\AlphaStrike.exe");
        _session = AppSession.Start(
            [AppSession.MakeGame("Alpha Strike")],
            gamesRoot: _folder.Root,
            prepareDataFolder: data =>
            {
                // Corrupt settings that cannot be backed up (a folder is in the backup's place),
                // so the store refuses to overwrite settings.json.
                File.WriteAllText(Path.Combine(data, "settings.json"), "[[[");
                Directory.CreateDirectory(Path.Combine(data, "settings.json.bad"));
            });

        // The load problem (with the scan on open that the default settings ask for) is announced first.
        if (!AppSession.WaitUntil(() => _session.Notifications.Count >= 1, ScanWait))
        {
            Assert.Fail($"The settings load problem should be announced at startup. Status bar: '{_session.StatusText}'.");
        }

        Thread.Sleep(QuietPeriod);
        int before = _session.Notifications.Count;

        Window dialog = _session.OpenDialogFromMenu("Settings", "Launcher settings...", "settingsDialog");
        Find(dialog, "minimizeAfterLaunchBox").AsCheckBox().Toggle();
        Find(dialog, "okButton").AsButton().Invoke();
        AssertEventually(() => _session.DialogClosed("settingsDialog"), () => "OK should close the Settings dialog.");

        const string expected = "The settings could not be saved, so they last only until the launcher closes.";
        AssertEventually(
            () => _session.Notifications.Count > before,
            () => $"OK with blocked settings should announce an error; spoken: {Spoken()}.");
        Thread.Sleep(QuietPeriod);
        Assert.AreEqual(before + 1, _session.Notifications.Count, $"Exactly one message after OK; spoken: {Spoken()}.");
        Assert.AreEqual(expected, _session.Notifications[^1], "Spoken error");
        Assert.AreEqual("[[[", File.ReadAllText(Path.Combine(_session.DataFolder, "settings.json")), "settings.json must be left as it was.");
        AssertFocusOnGame("Alpha Strike", "after OK with blocked settings (the app is still running)");
    }

    private void AssertMenuItems(string menu, string[] expected, AutomationElement[] items)
    {
        string[] actual = items.Select(i => i.Name).ToArray();
        if (!actual.SequenceEqual(expected))
        {
            Assert.Fail(
                $"{menu} menu items: expected [{string.Join(" | ", expected)}], " +
                $"got {actual.Length} item(s): [{string.Join(" | ", actual)}].{Environment.NewLine}{_session!.DescribeMenu(menu)}");
        }
    }

    private static bool IsScanSummary(string message) => ScanSummaryPattern().IsMatch(message);

    [GeneratedRegex(@"^Found \d+ games, \d+ need confirming, \d+ missing, \d+ folders skipped\.$")]
    private static partial Regex ScanSummaryPattern();

    private static AutomationElement Find(Window dialog, string automationId) =>
        dialog.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
        ?? throw new AssertFailedException($"'{automationId}' was not found in the dialog.");

    private void AssertFocusOnGame(string name, string when)
    {
        _session!.AssertFocusWithin(
            () => _session.GamesList, "games list", $"Focus should return to the games list {when}.");
        Assert.AreEqual(name, _session.SelectedRowName(), $"The same game should be selected {when}.");
    }

    private void SelectRow(string name)
    {
        AssertEventually(
            () => _session!.RowNames().Contains(name), () => $"Row '{name}' should be listed; rows are: {Rows()}.");
        _session!.GamesList.Items.Single(i => i.Name == name).Select();
        AssertEventually(
            () => _session.SelectedRowName() == name,
            () => $"UIA SelectionItem.Select on '{name}' did not take; selected is '{_session.SelectedRowName()}'.");
    }

    private string Rows() => string.Join(" | ", _session!.RowNames());

    private string Spoken() =>
        _session!.Notifications.Count == 0 ? "(nothing)" : string.Join(" | ", _session.Notifications);

    private static void AssertEventually(Func<bool> condition, Func<string> failureMessage)
    {
        if (!AppSession.WaitUntil(condition))
        {
            Assert.Fail($"{failureMessage()} (waited {AppSession.ShortWait.TotalSeconds} seconds)");
        }
    }

    /// <summary>A throwaway games folder under the temp folder; Dispose deletes it.</summary>
    private sealed class GamesFolder : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "gl-games-" + Guid.NewGuid().ToString("N"));

        /// <summary>Creates an empty file (and its folders) at this path relative to the root.</summary>
        public void AddFile(string relativePath)
        {
            string path = Path.Combine(Root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, []);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A leftover temp folder is harmless.
            }
        }
    }
}
