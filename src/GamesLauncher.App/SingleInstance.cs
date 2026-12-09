using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using GamesLauncher.Core.Scanning;

namespace GamesLauncher.App;

/// <summary>
/// One launcher per data folder: a second copy would keep its own list in memory and overwrite the
/// first copy's library.json. The guard is a named mutex whose name comes from a hash of the data
/// folder, so launchers with different data folders (the UI tests give each test its own) still run
/// side by side. A second copy asks the first to come to the front and then exits.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    /// <summary>The value the first launcher returns for <see cref="ShowMessage"/>, so the second knows it was heard.</summary>
    public static readonly IntPtr Acknowledged = new(0x4147_4C31); // "AGL1"

    private readonly Mutex _mutex;

    private SingleInstance(Mutex mutex) => _mutex = mutex;

    /// <summary>
    /// The window message (registered for this data folder only) that asks the running launcher to
    /// come to the front. Zero until <see cref="TryAcquire"/> has run.
    /// </summary>
    public static uint ShowMessage { get; private set; }

    /// <summary>The guard for this data folder, or null when another launcher already holds it.</summary>
    public static SingleInstance? TryAcquire(string dataFolder)
    {
        string key = FolderPaths.Canonical(dataFolder).ToUpperInvariant();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32];
        ShowMessage = RegisterWindowMessageW("AudioGamesLauncher-Show-" + hash);

        var mutex = new Mutex(initiallyOwned: false, @"Local\AudioGamesLauncher-" + hash);
        bool owned;
        try
        {
            owned = mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            owned = true; // The previous launcher ended without letting go; the folder is free now.
        }

        if (owned)
        {
            return new SingleInstance(mutex);
        }

        mutex.Dispose();
        return null;
    }

    /// <summary>
    /// Asks the running launcher for this data folder to come to the front. Only the top-level
    /// windows of other processes of this same program are asked (no keys, no clicks, nothing sent
    /// to any other program). True when one of them answered.
    /// </summary>
    public static bool BringExistingToFront()
    {
        if (ShowMessage == 0)
        {
            return false;
        }

        using var self = Process.GetCurrentProcess();
        var ourProcesses = new HashSet<uint>();
        foreach (Process process in Process.GetProcessesByName(self.ProcessName))
        {
            using (process)
            {
                if (process.Id != self.Id)
                {
                    ourProcesses.Add((uint)process.Id);
                }
            }
        }

        if (ourProcesses.Count == 0)
        {
            return false;
        }

        bool answered = false;
        EnumWindows(
            (hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out uint processId);
                if (!ourProcesses.Contains(processId))
                {
                    return true;
                }

                // The running launcher moves itself to the front; Windows lets it because this
                // process (just started by the user) passes on its right to do so.
                AllowSetForegroundWindow(processId);
                IntPtr sent = SendMessageTimeoutW(
                    hwnd, ShowMessage, IntPtr.Zero, IntPtr.Zero, AbortIfHung, 2000, out IntPtr result);
                if (sent != IntPtr.Zero && result == Acknowledged)
                {
                    answered = true;
                    return false; // Found it: stop looking.
                }

                return true;
            },
            IntPtr.Zero);
        return answered;
    }

    /// <summary>Brings this window (or the dialog open over it) to the front, restoring it if minimised.</summary>
    public static void ComeToFront(Form form)
    {
        if (form.IsDisposed)
        {
            return;
        }

        if (IsIconic(form.Handle))
        {
            ShowWindow(form.Handle, RestoreWindow);
        }

        // A dialog or message box open over the window is where the keyboard is: activate that.
        IntPtr target = GetLastActivePopup(form.Handle);
        SetForegroundWindow(target == IntPtr.Zero ? form.Handle : target);
    }

    public void Dispose()
    {
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }

    private const uint AbortIfHung = 0x0002;
    private const int RestoreWindow = 9;

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessageW(string message);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeoutW(
        IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeoutMs, out IntPtr result);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    private static extern IntPtr GetLastActivePopup(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
}
