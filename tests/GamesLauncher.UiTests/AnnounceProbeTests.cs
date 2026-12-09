using System.Collections.Concurrent;
using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace GamesLauncher.UiTests;

/// <summary>
/// Spike check: the probe's button raises a UI Automation notification that a client
/// (here FlaUI, in NVDA's place) receives. Run only through tools/HiddenDesktopRunner.
/// </summary>
[TestClass]
public sealed class AnnounceProbeTests
{
    private static readonly TimeSpan NotificationTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(15);

    private UIA3Automation? _automation;
    private Application? _app;
    private Window? _window;

    [TestCleanup]
    public void Cleanup()
    {
        try
        {
            if (_app is not null)
            {
                AppWindows.CloseOrKill(_app, _window);
            }
        }
        finally
        {
            try
            {
                _app?.Dispose();
            }
            finally
            {
                _automation?.Dispose();
            }
        }
    }

    [TestMethod]
    public void Notification_IsRaisedWithText()
    {
        _automation = new UIA3Automation();
        _app = Application.Launch(BuiltExe.Find(Path.Combine("tools", "AnnounceProbe"), "AnnounceProbe.exe"));
        // By title, never Process.MainWindowHandle (see AppWindows).
        Window window = _window = AppWindows.WaitForWindow(_app, _automation, "Announce Probe", null, StartupTimeout);

        Button sayButton = window.FindFirstDescendant(cf =>
                cf.ByControlType(ControlType.Button).And(cf.ByName("Say something")))
            ?.AsButton()
            ?? throw new AssertFailedException("The 'Say something' button was not found.");

        using var received = new BlockingCollection<string>();
        using (window.RegisterNotificationEvent(
                   TreeScope.Subtree,
                   (_, _, _, displayString, _) => received.Add(displayString)))
        {
            // Invoke pattern only: the hidden desktop has no mouse or keyboard input.
            sayButton.Invoke();

            Assert.IsTrue(
                WaitForMessage(received, "Probe message 1", NotificationTimeout),
                $"No notification 'Probe message 1' within {NotificationTimeout.TotalSeconds} seconds.");
        }
    }

    private static bool WaitForMessage(BlockingCollection<string> received, string expected, TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        TimeSpan remaining;
        while ((remaining = timeout - clock.Elapsed) > TimeSpan.Zero)
        {
            if (received.TryTake(out string? message, remaining) && message == expected)
            {
                return true;
            }
        }

        return false;
    }
}
