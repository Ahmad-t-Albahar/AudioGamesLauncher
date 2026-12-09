using System.Drawing;
using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace GamesLauncher.UiTests;

/// <summary>
/// NVDA's "read status bar" (NVDA+End) on the main window, replayed through UI Automation, the way
/// NVDA sees a .NET WinForms window (it has a server-side UIA provider). NVDA source, api.py:
/// getStatusBar takes the foreground object's location (for UIA, its BoundingRectangle: the whole
/// window, frame included), gets the object at its bottom-left pixel (left, top + height - 1), and
/// walks up the parents to the first status bar. getStatusBarText then reads the status bar's name,
/// then each child's name and value. Owner's check 02 heard "No status line found": that pixel is on
/// the window frame. Coordinates are physical pixels (this thread is made per-monitor DPI aware, as
/// NVDA is), so the check is right at any display scale. Run only through tools/HiddenDesktopRunner.
/// </summary>
[TestClass]
public sealed class StatusBarTests
{
    private AppSession? _session;

    [TestCleanup]
    public void Cleanup() => _session?.Dispose();

    [TestMethod]
    public void NvdaReadStatusBar_FindsTheStatusBarAndReadsItsText()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike"), AppSession.MakeGame("Beta Racer")]);
        Assert.AreEqual("2 games shown", _session.StatusText, "Status bar at start");
        Assert.AreEqual("2 games shown", ReadStatusBarAsNvda(), "NVDA+End at start");

        // A later message replaces it.
        _session.SetFilter("zzz");
        AssertEventually(() => ReadStatusBarAsNvda() == "No games match", () => $"NVDA+End after filtering read '{ReadStatusBarAsNvda()}'.");
    }

    /// <summary>
    /// The stretched left and bottom edges stay mouse resize edges: the child windows covering them
    /// answer WM_NCHITTEST with HTBOTTOMLEFT, HTBOTTOM and HTLEFT there, and normally elsewhere.
    /// </summary>
    [TestMethod]
    public void StretchedEdges_AnswerHitTestsAsResizeEdges()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")]);
        IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            IntPtr form = _session.Window.Properties.NativeWindowHandle.Value;
            IntPtr strip = _session.StatusBar.Properties.NativeWindowHandle.Value;
            IntPtr list = _session.GamesList.Properties.NativeWindowHandle.Value;
            IntPtr layout = GetParent(list);
            GetWindowRect(form, out Rect w);
            GetWindowRect(strip, out Rect s);

            Assert.AreEqual(w.Left, s.Left, "The status strip reaches the window's left edge.");
            Assert.AreEqual(w.Bottom, s.Bottom, "The status strip reaches the window's bottom edge.");
            Assert.AreEqual(16, HitTest(strip, w.Left, w.Bottom - 1), "Bottom-left corner: HTBOTTOMLEFT");
            Assert.AreEqual(15, HitTest(strip, (s.Left + s.Right) / 2, w.Bottom - 1), "Bottom edge: HTBOTTOM");
            Assert.AreEqual(1, HitTest(strip, (s.Left + s.Right) / 2, s.Top + 2), "Middle of the status strip: HTCLIENT");
            GetWindowRect(layout, out Rect l);
            Assert.AreEqual(10, HitTest(layout, w.Left, (l.Top + l.Bottom) / 2), "Left edge beside the list: HTLEFT");
        }
        finally
        {
            SetThreadDpiAwarenessContext(old);
        }
    }

    /// <summary>
    /// Maximized, the window fills the work area exactly (no frame past the screen edges), so the
    /// status strip is wholly on the screen and NVDA's bottom-left pixel is on it (owner, after the fix:
    /// "No status line found" with the window maximized).
    /// </summary>
    [TestMethod]
    public void Maximized_StatusStripStaysOnScreenAndNvdaReadsIt()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")]);
        _session.Window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);
        AssertEventually(() => _session.MainWindowState == WindowVisualState.Maximized, () => "The window should maximize.");
        IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            IntPtr form = _session.Window.Properties.NativeWindowHandle.Value;
            IntPtr strip = _session.StatusBar.Properties.NativeWindowHandle.Value;
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            GetMonitorInfo(MonitorFromWindow(form, 2), ref info);
            AssertEventually(
                () => GetWindowRect(strip, out Rect s) && s.Bottom <= info.Work.Bottom && s.Left >= info.Work.Left,
                () => GetWindowRect(strip, out Rect s) ? $"The status strip {s} should be inside the work area {info.Work}." : "no rect");
        }
        finally
        {
            SetThreadDpiAwarenessContext(old);
        }

        Assert.AreEqual("1 game shown", _session.StatusText, "Status bar when maximized");
        Assert.AreEqual("1 game shown", ReadStatusBarAsNvda(), "NVDA+End when maximized");

        // Back to normal, it still works.
        _session.Window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Normal);
        AssertEventually(() => _session.MainWindowState == WindowVisualState.Normal, () => "The window should restore.");
        AssertEventually(() => ReadStatusBarAsNvda() == "1 game shown", () => $"NVDA+End after restoring read '{ReadStatusBarAsNvda()}'.");
    }

    private static int HitTest(IntPtr hwnd, int x, int y) =>
        (int)SendMessage(hwnd, 0x0084, IntPtr.Zero, (IntPtr)(((y & 0xFFFF) << 16) | (x & 0xFFFF)));

    /// <summary>The text NVDA+End would speak, or a description of where the search ended.</summary>
    private string ReadStatusBarAsNvda()
    {
        IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4)); // per-monitor aware v2, as NVDA is
        try
        {
            var automation = _session!.Window.Automation;
            IntPtr hwnd = _session.Window.Properties.NativeWindowHandle.Value;
            Rectangle bounds = automation.FromHandle(hwnd).BoundingRectangle;
            var point = new Point(bounds.Left, bounds.Top + bounds.Height - 1);
            var walker = automation.TreeWalkerFactory.GetRawViewWalker();
            var path = new List<string>();
            AutomationElement? element = automation.FromPoint(point);
            while (element is not null)
            {
                ControlType type = element.Properties.ControlType.ValueOrDefault;
                path.Add($"{type} '{element.Properties.Name.ValueOrDefault}'");
                if (type == ControlType.StatusBar)
                {
                    var chunks = new List<string>();
                    string name = element.Properties.Name.ValueOrDefault ?? "";
                    for (AutomationElement? child = walker.GetFirstChild(element); child is not null; child = walker.GetNextSibling(child))
                    {
                        chunks.Add(child.Properties.Name.ValueOrDefault ?? "");
                        if (child.Patterns.Value.TryGetPattern(out var value))
                        {
                            chunks.Add(value.Value.ValueOrDefault ?? "");
                        }
                    }

                    string children = string.Join(" ", chunks.Where(c => !string.IsNullOrWhiteSpace(c)));
                    return name.Length > 0 ? (name + " " + children).TrimEnd() : children;
                }

                element = walker.GetParent(element);
            }

            return $"No status line found (bottom-left of {bounds} is ({point.X},{point.Y}); path: {string.Join(" < ", path)})";
        }
        finally
        {
            SetThreadDpiAwarenessContext(old);
        }
    }

    private static void AssertEventually(Func<bool> condition, Func<string> message)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > end)
            {
                Assert.Fail(message());
            }

            Thread.Sleep(100);
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetParent(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public override readonly string ToString() => $"({Left},{Top})-({Right},{Bottom})";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public int Flags;
    }
}
