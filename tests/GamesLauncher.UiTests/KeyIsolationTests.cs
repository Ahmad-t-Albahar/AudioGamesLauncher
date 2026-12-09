using FlaUI.Core.AutomationElements;
using FlaUI.Core.WindowsAPI;
using GamesLauncher.Core.Model;

namespace GamesLauncher.UiTests;

/// <summary>
/// Posted keys must not depend on the owner's real keyboard. WinForms adds the UI thread's held
/// modifiers (GetKeyState) to every key, so a Ctrl or Alt "stuck" in the app thread's key state
/// would turn F5 into Ctrl+F5, Enter into Alt+Enter, and Escape into Alt+Escape. Each test makes
/// the app thread believe a modifier is held (the app's test hook sets it with SetKeyboardState
/// in its own thread; no input is sent), then posts the key and checks that it still works,
/// because the app's key isolation (GAMESLAUNCHER_TEST_ISOLATE_KEYS, set by AppSession) clears
/// the modifiers before each posted key-down. Run only through tools/HiddenDesktopRunner.
///
/// Started with GAMESLAUNCHER_UITEST_DISABLE_KEY_ISOLATION=1 in the test process, the app runs
/// without the isolation, and these tests are expected to fail (Ctrl explains no Enter failure,
/// so Enter is tested with Alt only).
/// </summary>
[TestClass]
public sealed class KeyIsolationTests
{
    private static readonly TimeSpan ScanWait = TimeSpan.FromSeconds(15);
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
    [DataRow(VirtualKeyShort.ALT, "Alt")]
    [DataRow(VirtualKeyShort.CONTROL, "Ctrl")]
    public void HeldModifier_F5_StillRescans(VirtualKeyShort modifier, string name)
    {
        _folder = new TestGamesFolder();
        _folder.AddEmptyFile(@"Alpha Strike\AlphaStrike.exe");
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")], gamesRoot: _folder.Root);
        FocusGamesList();

        _session.HoldModifierInApp(modifier);
        _session.PressKey(_session.GamesList, VirtualKeyShort.F5);

        if (!AppSession.WaitUntil(() => _session.Notifications.Any(n => n.StartsWith("Found ", StringComparison.Ordinal)), ScanWait))
        {
            Assert.Fail(
                $"With {name} stuck in the app thread's key state, a posted F5 should still rescan and announce a summary; " +
                $"spoken: {Spoken()}. {Diagnostics()}");
        }

        AssertIsolationCleared(name);
    }

    [TestMethod]
    public void HeldAlt_Enter_StillPlays()
    {
        _folder = new TestGamesFolder();
        _folder.AddProgram(@"Alpha Strike\AlphaStrike.exe");
        Game alpha = AppSession.MakeGame("Alpha Strike");
        alpha.Entries = [new LaunchEntry("Alpha Strike", "AlphaStrike.exe")];
        alpha.CandidateExes = ["AlphaStrike.exe"];
        _session = AppSession.Start([alpha], gamesRoot: _folder.Root);
        AssertEventually(() => _session.RowNames().Contains("Alpha Strike"), () => $"Rows: {Rows()}.");
        _session.GamesList.Items.Single(i => i.Name == "Alpha Strike").Select();
        AssertEventually(() => _session.SelectedRowName() == "Alpha Strike", () => $"Selected: '{_session.SelectedRowName()}'.");
        FocusGamesList();

        _session.HoldModifierInApp(VirtualKeyShort.ALT);
        _session.PressKey(_session.GamesList, VirtualKeyShort.RETURN);

        if (!AppSession.WaitUntil(() => _session.Launches.Count >= 1, LaunchWait))
        {
            Assert.Fail(
                "With Alt stuck in the app thread's key state, a posted Enter on an Ok game should still start it; " +
                $"no start was recorded within {LaunchWait.TotalSeconds} seconds. Spoken: {Spoken()}. {Diagnostics()}");
        }

        AssertIsolationCleared("Alt");
    }

    [TestMethod]
    [DataRow(VirtualKeyShort.ALT, "Alt")]
    [DataRow(VirtualKeyShort.CONTROL, "Ctrl")]
    public void HeldModifier_EscapeInDialog_StillCancels(VirtualKeyShort modifier, string name)
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")]);
        Window dialog = _session.OpenDialogFromMenu("Settings", "Launcher settings...", "settingsDialog");
        AutomationElement scanOnOpen = dialog.FindFirstDescendant(cf => cf.ByAutomationId("scanOnOpenBox"))
            ?? throw new AssertFailedException("'scanOnOpenBox' was not found in the Settings dialog.");
        _session.AssertFocusWithin(
            () => scanOnOpen, "first check box", "The Settings dialog should open with focus on its first check box.");

        _session.HoldModifierInApp(modifier);
        _session.PressKey(scanOnOpen, VirtualKeyShort.ESCAPE);

        if (!AppSession.WaitUntil(() => _session.DialogClosed("settingsDialog")))
        {
            Assert.Fail(
                $"With {name} stuck in the app thread's key state, a posted Escape should still close the Settings dialog " +
                $"(waited {AppSession.ShortWait.TotalSeconds} seconds). {Diagnostics()}");
        }

        AssertIsolationCleared(name);
    }

    /// <summary>The key worked; with the isolation on, the app's log must also say it cleared the stuck modifier.</summary>
    private void AssertIsolationCleared(string name)
    {
        if (!_session!.KeyIsolation)
        {
            return; // Started without isolation on purpose; reaching here means the key worked anyway.
        }

        // The app writes "key isolation: cleared Ctrl, Alt before WM_KEYDOWN F5 (...)"; only the list
        // before " before " counts, since the rest of the line names every key's state.
        const string marker = "key isolation: cleared ";
        bool cleared = _session.ReadAppKeyLog()
            .Split(Environment.NewLine)
            .Select(line => line.IndexOf(marker, StringComparison.Ordinal) is int at and >= 0
                ? line[(at + marker.Length)..]
                : null)
            .Any(rest => rest is not null
                && rest.Split(" before ", 2)[0].Split(", ").Contains(name, StringComparer.Ordinal));
        Assert.IsTrue(
            cleared,
            $"The app's key log should show the isolation clearing {name}, which proves the stuck modifier was really " +
            $"in place and was cleared. Log: {_session.AppKeyLog}");
    }

    private void FocusGamesList()
    {
        _session!.FocusByUia(_session.GamesList, "games list");
        if (!AppSession.WaitUntil(() => _session.Win32FocusIsOn(_session.GamesList)))
        {
            Assert.Fail($"Before the key, Windows focus should be on the games list. {_session.DescribeWin32Focus()}");
        }
    }

    private string Diagnostics() =>
        $"Key isolation was {(_session!.KeyIsolation ? "on" : "OFF")}. {_session.DescribeWin32Focus()} " +
        $"Other windows of the app: {_session.DescribeOtherAppWindows()}";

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
