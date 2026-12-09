using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.WindowsAPI;
using GamesLauncher.Core.Model;

namespace GamesLauncher.UiTests;

/// <summary>
/// The main window as UI Automation (and so NVDA) sees it: names, control types, selection,
/// keyboard focus and notifications. Run only through tools/HiddenDesktopRunner.
/// Expected texts are written out here, not taken from the app, so the test checks what the user hears.
/// </summary>
[TestClass]
public sealed class MainWindowTests
{
    /// <summary>Long enough for a notification that should not come to have arrived.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(700);

    /// <summary>The app announces startup problems 1.5 seconds after it is shown; wait well past that.</summary>
    private static readonly TimeSpan StartupAnnouncementWait = TimeSpan.FromSeconds(5);

    private AppSession? _session;

    [TestCleanup]
    public void Cleanup() => _session?.Dispose();

    private static Game[] ThreeGames() =>
    [
        AppSession.MakeGame("Zeta Quest"),
        AppSession.MakeGame("alpha strike"),
        AppSession.MakeGame("Beta Racer", GameStatus.NeedsConfirmation, notes: "a racing game"),
    ];

    [TestMethod]
    public void Start_FocusIsOnFirstGame()
    {
        _session = AppSession.Start(ThreeGames());

        Assert.AreEqual("Audio Games Launcher", _session.Window.Title, "Window title");
        _session.AssertFocusWithin(
            () => _session.GamesList, "games list", "Keyboard focus should be in the games list when the window opens.");
        AssertEventually(
            () => _session.SelectedRowName() == "alpha strike",
            () => $"The first game, 'alpha strike', should be selected; selected is '{_session.SelectedRowName()}'.");
        CollectionAssert.AreEqual(
            new[] { "alpha strike", "Beta Racer, please confirm program", "Zeta Quest" },
            _session.RowNames(),
            "Rows should be sorted by name, ignoring case, with the status after the name.");
        Assert.AreEqual("3 games shown", _session.StatusText, "Status bar after start");
    }

    [TestMethod]
    public void Controls_HaveAccessibleNames()
    {
        _session = AppSession.Start(ThreeGames());

        TextBox filter = _session.FilterBox;
        Assert.AreEqual(ControlType.Edit, filter.ControlType, "Filter box control type");
        Assert.AreEqual("Filter games", filter.Name, "Filter box name");

        ListBox list = _session.GamesList;
        Assert.AreEqual(ControlType.List, list.ControlType, "Games list control type");
        Assert.AreEqual("Games", list.Name, "Games list name");
        foreach (ListBoxItem item in list.Items)
        {
            Assert.AreEqual(ControlType.ListItem, item.ControlType, $"Control type of row '{item.Name}'");
            Assert.IsFalse(string.IsNullOrWhiteSpace(item.Name), "Every row should have a name.");
        }

        AutomationElement? label = _session.Window.FindFirstDescendant(cf =>
            cf.ByControlType(ControlType.Text).And(cf.ByName("Filter games")));
        Assert.IsNotNull(label, "A text label 'Filter games' should be present (mnemonic '&' removed).");

        Assert.AreEqual(ControlType.StatusBar, _session.StatusBar.ControlType, "Status strip control type");

        // Last, so a failure here does not hide the checks above.
        string accessKey = filter.Properties.AccessKey.ValueOrDefault ?? "";
        Assert.AreEqual(
            "Alt+F", accessKey, ignoreCase: true,
            $"UIA AccessKey property of the filter box: expected 'Alt+F' from the label '&Filter games', got '{accessKey}'.");
    }

    [TestMethod]
    public void Filter_NarrowsListAndEscapeClears()
    {
        Game[] games =
        [
            AppSession.MakeGame("Alpha Strike"),
            AppSession.MakeGame("Beta Racer"),
            AppSession.MakeGame("Gamma Quest", notes: "Plays like ALPHA centauri"),
        ];
        _session = AppSession.Start(games);
        AssertEventually(() => _session.SelectedRowName() == "Alpha Strike", () => "Initial selection");

        // Select the third game, which the filter keeps through its notes: the selection must stay on it.
        _session.GamesList.Items.Single(i => i.Name == "Gamma Quest").Select();
        AssertEventually(
            () => _session.SelectedRowName() == "Gamma Quest",
            () => $"UIA SelectionItem.Select on 'Gamma Quest' did not take; selected is '{_session.SelectedRowName()}'.");

        _session.FocusByUia(_session.FilterBox, "filter box");
        _session.SetFilter("alpha");
        AssertEventually(
            () => _session.RowNames().SequenceEqual(["Alpha Strike", "Gamma Quest"]),
            () => $"Filter 'alpha' should show one name match and one notes match; rows are: {Rows()}.");
        Assert.AreEqual("Gamma Quest", _session.SelectedRowName(), "The selected game is still shown, so it should stay selected.");
        AssertEventually(() => _session.StatusText == "2 games shown", () => $"Status bar is '{_session.StatusText}'.");

        _session.PressKey(_session.FilterBox, VirtualKeyShort.ESCAPE);
        AssertEventually(
            () => _session.FilterBox.Text.Length == 0,
            () => $"Escape (posted WM_KEYDOWN to the filter box) should clear it; it holds '{_session.FilterBox.Text}'.");
        AssertEventually(
            () => _session.RowNames().Length == 3,
            () => $"After Escape every game should be back; rows are: {Rows()}.");
        Assert.AreEqual("Gamma Quest", _session.SelectedRowName(), "Selection after Escape");
        AssertEventually(() => _session.StatusText == "3 games shown", () => $"Status bar is '{_session.StatusText}'.");
        _session.AssertFocusWithin(
            () => _session.FilterBox, "filter box", "Escape should leave focus in the filter box.");

        Thread.Sleep(QuietPeriod);
        Assert.IsEmpty(
            _session.Notifications,
            $"Filtering with matches should only update the status bar, but these were spoken: {Spoken()}.");
    }

    [TestMethod]
    public void Filter_NoMatch_ShowsSingleRow()
    {
        _session = AppSession.Start(ThreeGames());
        AssertEventually(() => _session.SelectedRowName() == "alpha strike", () => "Initial selection");

        _session.FocusByUia(_session.FilterBox, "filter box");
        _session.SetFilter("zzz");
        AssertEventually(
            () => _session.RowNames().SequenceEqual(["No games match"]),
            () => $"A filter with no match should leave one row, 'No games match'; rows are: {Rows()}.");
        Assert.AreEqual("No games match", _session.SelectedRowName(), "The placeholder row should be selected.");
        AssertEventually(
            () => _session.Notifications.Count == 1,
            () => $"Entering the no-match state should speak once; spoken: {Spoken()}.");
        Assert.AreEqual("No games match", _session.Notifications[0], "Spoken text");
        Assert.AreEqual("No games match", _session.StatusText, "Status bar");

        // Typing more while nothing matches must not speak again over the typed characters.
        _session.SetFilter("zzzz");
        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, _session.Notifications, $"Still no match: nothing more should be spoken; spoken: {Spoken()}.");

        // Enter on the placeholder row starts nothing and says once why.
        _session.FocusByUia(_session.GamesList, "games list");
        _session.PressKey(_session.GamesList, VirtualKeyShort.RETURN);
        AssertEventually(
            () => _session.Notifications.Count >= 2,
            () => $"Enter on the placeholder should say that no game is selected; spoken: {Spoken()}.");
        Thread.Sleep(QuietPeriod);
        CollectionAssert.AreEqual(new[] { "No games match" }, _session.RowNames(), "Rows after Enter on the placeholder");
        Assert.HasCount(2, _session.Notifications, $"Enter on the placeholder should speak exactly once; spoken: {Spoken()}.");
        Assert.AreEqual("No game is selected, because no games match the filter.", _session.Notifications[1], "Spoken text");
        _session.AssertFocusWithin(
            () => _session.GamesList, "games list", "Enter on the placeholder should leave focus in the list.");
    }

    [TestMethod]
    public void EmptyLibrary_ShowsPlaceholderRow()
    {
        _session = AppSession.Start();

        AssertEventually(
            () => _session.RowNames().SequenceEqual(["No games in the list yet"]),
            () => $"An empty library should show one row, 'No games in the list yet'; rows are: {Rows()}.");
        AssertEventually(
            () => _session.SelectedRowName() == "No games in the list yet",
            () => "The placeholder row should be selected so NVDA reads it on focus.");
        _session.AssertFocusWithin(
            () => _session.GamesList, "games list", "Keyboard focus should be in the games list.");
        Assert.AreEqual("No games in the list yet", _session.StatusText, "Status bar");
    }

    [TestMethod]
    public void EmptyLibrary_TypingAFilter_StillSaysTheListIsEmpty()
    {
        _session = AppSession.Start();
        AssertEventually(
            () => _session.SelectedRowName() == "No games in the list yet", () => "Initial placeholder row");

        _session.FocusByUia(_session.FilterBox, "filter box");
        _session.SetFilter("zzz");

        // The list is empty because there are no games, not because of the filter.
        AssertEventually(
            () => _session.StatusText == "No games in the list yet",
            () => $"With no games, a filter should leave the status 'No games in the list yet'; it is '{_session.StatusText}'.");
        CollectionAssert.AreEqual(new[] { "No games in the list yet" }, _session.RowNames(), "Rows with a filter on an empty list");
        Thread.Sleep(QuietPeriod);
        Assert.IsFalse(
            _session.Notifications.Contains("No games match"),
            $"'No games match' would be misleading when the list has no games; spoken: {Spoken()}.");
    }

    [TestMethod]
    public void TabOrder_FilterThenList()
    {
        _session = AppSession.Start(ThreeGames());
        _session.AssertFocusWithin(
            () => _session.GamesList, "games list", "Keyboard focus should start in the games list.");

        // Tab from the list wraps to the filter box: the status bar is not a tab stop.
        _session.PressKey(_session.GamesList, VirtualKeyShort.TAB);
        _session.AssertFocusWithin(
            () => _session.FilterBox, "filter box",
            "Tab (posted WM_KEYDOWN to the games list) should move focus to the filter box.");

        _session.PressKey(_session.FilterBox, VirtualKeyShort.TAB);
        _session.AssertFocusWithin(
            () => _session.GamesList, "games list",
            "Tab (posted WM_KEYDOWN to the filter box) should move focus to the games list.");
        Assert.AreEqual("alpha strike", _session.SelectedRowName(), "Selection after tabbing back to the list");
    }

    [TestMethod]
    public void FilterLabel_AltF_MovesFocusToFilter()
    {
        _session = AppSession.Start(ThreeGames());
        _session.AssertFocusWithin(
            () => _session.GamesList, "games list", "Keyboard focus should start in the games list.");

        _session.PressKey(_session.GamesList, VirtualKeyShort.KEY_F, alt: true);
        _session.AssertFocusWithin(
            () => _session.FilterBox, "filter box",
            "Alt+F (posted WM_SYSKEYDOWN, WM_SYSCHAR 'f', WM_SYSKEYUP to the games list) should move focus " +
            "to the filter box through the label's mnemonic.");
    }

    private const string LibraryProblem =
        "library.json could not be read, so the list starts empty. A copy was kept as library.json.bad.";

    private const string SettingsProblem =
        "settings.json could not be read, so default settings are used. A copy was kept as settings.json.bad.";

    [TestMethod]
    public void Load_CorruptLibrary_AnnouncesProblem()
    {
        _session = AppSession.StartWithRawFiles("{ this is not json");
        AssertSingleStartupAnnouncement(LibraryProblem);
    }

    [TestMethod]
    public void Load_CorruptLibraryAndSettings_AnnouncesBothOnce()
    {
        _session = AppSession.StartWithRawFiles("{ this is not json", settingsJson: "[[[");
        AssertSingleStartupAnnouncement($"{LibraryProblem} {SettingsProblem}");
    }

    [TestMethod]
    public void Filter_SelectedGameFilteredOut_SelectsFirstMatch()
    {
        _session = AppSession.Start(FilterGames());
        SelectRow("Beta Racer");

        _session.FocusByUia(_session.FilterBox, "filter box");
        _session.SetFilter("alpha");
        AssertEventually(
            () => _session.RowNames().SequenceEqual(["Alpha Strike", "Gamma Quest"]),
            () => $"Filter 'alpha' rows are: {Rows()}.");
        AssertEventually(
            () => _session.SelectedRowName() == "Alpha Strike",
            () => $"The selected game was filtered out, so the first match should be selected; selected is '{_session.SelectedRowName()}'.");
        AssertEventually(() => _session.StatusText == "2 games shown", () => $"Status bar is '{_session.StatusText}'.");
    }

    [TestMethod]
    public void Filter_NoMatchThenBack_ReselectsLastGame()
    {
        _session = AppSession.Start(FilterGames());
        SelectRow("Zeta Quest");
        _session.FocusByUia(_session.FilterBox, "filter box");

        _session.SetFilter("zeta");
        AssertEventually(
            () => _session.RowNames().SequenceEqual(["Zeta Quest"]), () => $"Filter 'zeta' rows are: {Rows()}.");
        AssertEventually(
            () => _session.StatusText == "1 game shown",
            () => $"One match: the status bar should say '1 game shown', not '{_session.StatusText}'.");

        // A typo: nothing matches, the placeholder row is selected.
        _session.SetFilter("zetaz");
        AssertEventually(
            () => _session.RowNames().SequenceEqual(["No games match"]), () => $"Filter 'zetaz' rows are: {Rows()}.");

        // A filter matching two games, with the remembered game second: without the memory, the
        // first row ('Gamma Quest') would be selected.
        _session.SetFilter("quest");
        AssertEventually(
            () => _session.RowNames().SequenceEqual(["Gamma Quest", "Zeta Quest"]),
            () => $"Filter 'quest' rows are: {Rows()}.");
        AssertEventually(
            () => _session.SelectedRowName() == "Zeta Quest",
            () => "After leaving the no-match state, the last game selected, 'Zeta Quest', should be selected " +
                $"again, not the first row; selected is '{_session.SelectedRowName()}'.");
        AssertEventually(() => _session.StatusText == "2 games shown", () => $"Status bar is '{_session.StatusText}'.");

        // No match again, then Escape: every game is back, and the remembered game (last row) is selected.
        _session.SetFilter("zzz");
        AssertEventually(
            () => _session.RowNames().SequenceEqual(["No games match"]), () => $"Filter 'zzz' rows are: {Rows()}.");
        _session.PressKey(_session.FilterBox, VirtualKeyShort.ESCAPE);
        AssertEventually(
            () => _session.RowNames().Length == 4,
            () => $"After Escape every game should be back; rows are: {Rows()}.");
        Assert.AreEqual(
            "Zeta Quest", _session.SelectedRowName(),
            "After Escape from a no-match filter, the last selected game should be selected again, not the first row.");
        AssertEventually(() => _session.StatusText == "4 games shown", () => $"Status bar is '{_session.StatusText}'.");
    }

    [TestMethod]
    public void List_TypeAhead_JumpsToGameByFirstLetter()
    {
        _session = AppSession.Start(FilterGames());
        _session.AssertFocusWithin(
            () => _session.GamesList, "games list", "Keyboard focus should start in the games list.");
        Assert.AreEqual("Alpha Strike", _session.SelectedRowName(), "Initial selection");

        _session.TypeChar(_session.GamesList, 'z');
        AssertEventually(
            () => _session.SelectedRowName() == "Zeta Quest",
            () => "Typing 'z' (posted WM_CHAR to the games list) should select the first game starting with Z, " +
                $"'Zeta Quest'; selected is '{_session.SelectedRowName()}'.");
    }

    private static Game[] FilterGames() =>
    [
        AppSession.MakeGame("Zeta Quest"),
        AppSession.MakeGame("Alpha Strike"),
        AppSession.MakeGame("Beta Racer"),
        AppSession.MakeGame("Gamma Quest", notes: "Plays like ALPHA centauri"),
    ];

    private void SelectRow(string name)
    {
        AssertEventually(
            () => _session!.RowNames().Contains(name), () => $"Row '{name}' should be listed; rows are: {Rows()}.");
        _session!.GamesList.Items.Single(i => i.Name == name).Select();
        AssertEventually(
            () => _session.SelectedRowName() == name,
            () => $"UIA SelectionItem.Select on '{name}' did not take; selected is '{_session.SelectedRowName()}'.");
    }

    /// <summary>
    /// Checks a startup load problem: the listener was in place before it was raised, it is spoken
    /// exactly once with this text, the status bar keeps it, and focus stays in the list.
    /// </summary>
    private void AssertSingleStartupAnnouncement(string expected)
    {
        AppSession session = _session!;

        // Proves the listener was registered before the app raised its announcement. Uses the same
        // reader as StatusText (MSAA child of the status strip).
        if (session.StatusTextWhenListening is null)
        {
            string now;
            try
            {
                now = $"reading it now gives '{session.StatusText}'.";
            }
            catch (AssertFailedException ex)
            {
                now = ex.Message;
            }

            Assert.Fail(
                "The status text could not be read just after the listener was registered, so the test cannot " +
                $"prove it was listening in time. {now}");
        }

        Assert.DoesNotContain(
            "could not be read", session.StatusTextWhenListening,
            "The load problem was already in the status bar when the test started listening, so its " +
            "notification may have been missed: the app's startup announcement delay is too short.");

        if (!AppSession.WaitUntil(() => session.Notifications.Count >= 1, StartupAnnouncementWait))
        {
            Assert.Fail(
                $"A load problem should be announced, but nothing was spoken within " +
                $"{StartupAnnouncementWait.TotalSeconds} seconds. Status bar: '{session.StatusText}'.");
        }

        Thread.Sleep(QuietPeriod);
        Assert.HasCount(1, session.Notifications, $"Exactly one combined announcement expected; spoken: {Spoken()}.");
        Assert.AreEqual(expected, session.Notifications[0], "Spoken load problem");
        Assert.AreEqual(expected, session.StatusText, "The status bar should keep the problem for NVDA+End.");
        session.AssertFocusWithin(
            () => session.GamesList, "games list", "After the announcement focus should still be in the games list.");
        Assert.AreEqual("No games in the list yet", session.SelectedRowName(), "Selected row");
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
}
