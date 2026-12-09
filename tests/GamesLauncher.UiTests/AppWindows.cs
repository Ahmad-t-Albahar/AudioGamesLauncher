using System.Diagnostics;
using System.Runtime.InteropServices;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace GamesLauncher.UiTests;

/// <summary>
/// Finds and closes an app's own window by identity. Process.MainWindowHandle (and so FlaUI's
/// GetMainWindow and Application.Close) can pick another top-level window of the process: in
/// hidden-desktop run 6 it returned the text-input framework's "Input Indicator overlay window"
/// (class UAC_InputIndicatorOverlayWnd). So never use those; match the form itself.
/// </summary>
internal static class AppWindows
{
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Waits for the process's top-level Window element with this title (and AutomationId, when given).
    /// On timeout the message lists every top-level window the process has.
    /// </summary>
    public static Window WaitForWindow(
        Application app, UIA3Automation automation, string title, string? automationId, TimeSpan timeout)
    {
        Window? found = null;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < timeout)
        {
            found = TopLevelWindows(app, automation).FirstOrDefault(w => IsTheWindow(w, title, automationId));
            if (found is not null)
            {
                return found;
            }

            Thread.Sleep(100);
        }

        string windows = string.Join(
            Environment.NewLine,
            TopLevelWindows(app, automation).Select(w => "  " + Describe(w)).DefaultIfEmpty("  (none)"));
        throw new AssertFailedException(
            $"The window \"{title}\"" + (automationId is null ? "" : $" (AutomationId '{automationId}')") +
            $" did not appear within {timeout.TotalSeconds} seconds. Top-level windows of process {app.ProcessId}:" +
            $"{Environment.NewLine}{windows}");
    }

    /// <summary>
    /// Closes the given window (UIA Window pattern, else WM_CLOSE posted to its own handle after a
    /// process check), waits for the process to exit, and kills it if it has not. Never throws.
    /// </summary>
    public static void CloseOrKill(Application app, Window? window)
    {
        bool exited = false;
        try
        {
            if (window is not null)
            {
                RequestClose(app, window);
            }

            using Process process = Process.GetProcessById(app.ProcessId);
            exited = process.WaitForExit(CloseTimeout);
        }
        catch (ArgumentException)
        {
            exited = true; // GetProcessById: the process has already exited.
        }
        catch (Exception)
        {
            exited = false; // Any other failure: fall through to Kill.
        }
        finally
        {
            if (!exited)
            {
                try
                {
                    app.Kill();
                }
                catch (Exception)
                {
                    // Already gone, or cannot be ended; the runner's job object ends it at the latest.
                }
            }
        }
    }

    private static void RequestClose(Application app, Window window)
    {
        if (window.Patterns.Window.TryGetPattern(out var pattern))
        {
            pattern.Close();
            return;
        }

        IntPtr hwnd = window.Properties.NativeWindowHandle.ValueOrDefault;
        GetWindowThreadProcessId(hwnd, out uint processId);
        if (hwnd != IntPtr.Zero && processId == (uint)app.ProcessId)
        {
            PostMessageW(hwnd, WmClose, 0, 0);
        }
    }

    private static Window[] TopLevelWindows(Application app, UIA3Automation automation)
    {
        try
        {
            return app.GetAllTopLevelWindows(automation);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return [];
        }
    }

    private static bool IsTheWindow(Window window, string title, string? automationId)
    {
        try
        {
            return window.ControlType == ControlType.Window
                && window.Name == title
                && (automationId is null || window.AutomationId == automationId);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return false;
        }
    }

    private static string Describe(AutomationElement element)
    {
        try
        {
            return $"{element.Properties.ControlType.ValueOrDefault} \"{element.Properties.Name.ValueOrDefault}\" " +
                $"id={element.Properties.AutomationId.ValueOrDefault} class={element.Properties.ClassName.ValueOrDefault}";
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return $"(unreadable: {ex.Message})";
        }
    }

    private const uint WmClose = 0x0010;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, nuint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
}
