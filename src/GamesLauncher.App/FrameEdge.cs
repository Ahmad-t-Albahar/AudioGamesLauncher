using System.Runtime.InteropServices;

namespace GamesLauncher.App;

/// <summary>
/// Makes NVDA's "read status bar" (NVDA+End) find the main window's status bar.
/// </summary>
/// <remarks>
/// NVDA (source/api.py, getStatusBar) takes the foreground object's rectangle, looks at the object
/// at its bottom-left pixel, and walks up to the first status bar. A .NET WinForms window is a UI
/// Automation window to NVDA, and its UIA rectangle is the whole window, frame included, so that
/// pixel lies on the invisible resize border at the bottom left: the search ends on the window and
/// NVDA says "No status line found" (owner's NVDA check 02). The window's UIA rectangle and hit
/// testing are internal to WinForms, so instead the client area is stretched over the left and
/// bottom frame edges (WM_NCCALCSIZE): that pixel is then on the status strip, docked at the bottom.
/// The stretched edges stay draggable for mouse resizing: the child windows that cover them answer
/// WM_NCHITTEST with HTLEFT, HTBOTTOM or HTBOTTOMLEFT there, as StatusStrip's sizing grip does with
/// HTBOTTOMRIGHT.
/// Maximized, Windows normally puts the frame past the screen edges, so the pixel is off the screen
/// (owner: "No status line found" with the window maximized). So the window maximizes to exactly
/// the monitor's work area (WM_GETMINMAXINFO), and its client area then covers the left, right and
/// bottom frame edges too; those edges are not resize edges while maximized.
/// </remarks>
internal sealed class FrameEdge
{
    private const int WmGetMinMaxInfo = 0x0024;
    private const int WmNcCalcSize = 0x0083;
    private const int WmNcHitTest = 0x0084;
    private const int HtLeft = 10;
    private const int HtBottom = 15;
    private const int HtBottomLeft = 16;
    private const int GwlStyle = -16;
    private const long WsMinimize = 0x20000000;
    private const long WsMaximize = 0x01000000;
    private const int MonitorDefaultToNearest = 2;

    private readonly Form _form;

    /// <summary>The form's base window procedure.</summary>
    public delegate void BaseWndProc(ref Message m);

    /// <summary>Width of the left frame edge now inside the client area, in pixels (0 when not stretched).</summary>
    public int Left { get; private set; }

    /// <summary>Height of the bottom frame edge now inside the client area, in pixels (0 when not stretched).</summary>
    public int Bottom { get; private set; }

    public FrameEdge(Form form)
    {
        _form = form;
    }

    /// <summary>
    /// Handles WM_GETMINMAXINFO (maximize to the work area exactly) and WM_NCCALCSIZE (let Windows
    /// compute the normal client area, then move its sides out to the window's edges) for the form.
    /// Returns false for other messages.
    /// </summary>
    public bool TryProcess(ref Message m, BaseWndProc baseWndProc)
    {
        if (m.Msg == WmGetMinMaxInfo)
        {
            baseWndProc(ref m);
            MaximizeToWorkArea(m.HWnd, m.LParam);
            return true;
        }

        if (m.Msg != WmNcCalcSize)
        {
            return false;
        }

        long style = GetWindowLongPtr(m.HWnd, GwlStyle).ToInt64();
        bool minimized = (style & WsMinimize) != 0;
        bool maximized = !minimized && (style & WsMaximize) != 0;

        // Both forms of the message start with the proposed window rectangle and end with the
        // client rectangle in the same place (the first RECT of NCCALCSIZE_PARAMS, or the RECT).
        Rect window = Marshal.PtrToStructure<Rect>(m.LParam);
        baseWndProc(ref m);
        if (minimized)
        {
            Left = 0;
            Bottom = 0;
            return true;
        }

        Rect client = Marshal.PtrToStructure<Rect>(m.LParam);
        Left = maximized ? 0 : Math.Max(0, client.Left - window.Left);
        Bottom = maximized ? 0 : Math.Max(0, window.Bottom - client.Bottom);
        client.Left = window.Left;
        client.Bottom = window.Bottom;
        if (maximized)
        {
            client.Right = window.Right;
        }

        Marshal.StructureToPtr(client, m.LParam, fDeleteOld: false);
        return true;
    }

    /// <summary>Sets the maximized position and size to the work area of the window's monitor.</summary>
    private static void MaximizeToWorkArea(IntPtr hwnd, IntPtr minMaxInfo)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, MonitorDefaultToNearest), ref info))
        {
            return;
        }

        MinMaxInfo mmi = Marshal.PtrToStructure<MinMaxInfo>(minMaxInfo);
        mmi.MaxPositionX = info.Work.Left - info.Monitor.Left;
        mmi.MaxPositionY = info.Work.Top - info.Monitor.Top;
        mmi.MaxSizeX = info.Work.Right - info.Work.Left;

        // One pixel short of the work area's height: a size that fills the work area is taken by
        // Windows as an ordinary maximize and grown by the frame again, past the screen edges
        // (observed on the hidden desktop, 2026-12-09: asked 0,0 1920x1044, got -11,-11 1942x1066;
        // 1920x1043 is used as given). The free row also lets an auto-hiding taskbar appear.
        mmi.MaxSizeY = info.Work.Bottom - info.Work.Top - 1;
        Marshal.StructureToPtr(mmi, minMaxInfo, fDeleteOld: false);
    }

    /// <summary>
    /// Makes the given child answer mouse hit tests on the stretched edges with the matching
    /// resize edge, so dragging there resizes the window.
    /// </summary>
    public void CoverEdgesWith(Control child)
    {
        var tester = new EdgeHitTester(this);
        child.HandleCreated += (_, _) => tester.AssignHandle(child.Handle);
        child.HandleDestroyed += (_, _) => tester.ReleaseHandle();
        if (child.IsHandleCreated)
        {
            tester.AssignHandle(child.Handle);
        }
    }

    /// <summary>The resize edge at a screen point (in the form's pixels), or 0 if it is not on a stretched edge.</summary>
    private int EdgeAt(int x, int y)
    {
        if (!_form.IsHandleCreated || (Left == 0 && Bottom == 0) || !GetWindowRect(_form.Handle, out Rect window))
        {
            return 0;
        }

        bool left = x >= window.Left && x < window.Left + Left;
        bool bottom = y < window.Bottom && y >= window.Bottom - Bottom;
        return left && bottom ? HtBottomLeft : left ? HtLeft : bottom ? HtBottom : 0;
    }

    private sealed class EdgeHitTester(FrameEdge edge) : NativeWindow
    {
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmNcHitTest)
            {
                long lParam = m.LParam.ToInt64();
                int x = (short)(lParam & 0xFFFF);
                int y = (short)((lParam >> 16) & 0xFFFF);
                int code = edge.EdgeAt(x, y);
                if (code != 0)
                {
                    m.Result = code;
                    return;
                }
            }

            base.WndProc(ref m);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public int ReservedX;
        public int ReservedY;
        public int MaxSizeX;
        public int MaxSizeY;
        public int MaxPositionX;
        public int MaxPositionY;
        public int MinTrackSizeX;
        public int MinTrackSizeY;
        public int MaxTrackSizeX;
        public int MaxTrackSizeY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public int Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
}
