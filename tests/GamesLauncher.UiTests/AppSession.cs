using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.EventHandlers;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;
using GamesLauncher.Core.Model;

namespace GamesLauncher.UiTests;

/// <summary>
/// Starts the launcher against a temporary data folder and gives tests its main controls.
/// Run only through tools/HiddenDesktopRunner.
///
/// Safety: nothing here injects real input (no FlaUI Keyboard or Mouse, no SendInput). Keys are
/// posted only to window handles that belong to the app under test; see <see cref="PressKey"/>.
/// </summary>
internal sealed class AppSession : IDisposable
{
    public static readonly TimeSpan ShortWait = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(15);

    private readonly string _dataFolder;
    private readonly UIA3Automation _automation = new();
    private readonly ConcurrentQueue<string> _notifications = new();
    private NotificationEventHandlerBase? _notificationHandler;
    private readonly List<Task> _menuInvokes = [];
    private Application? _app;
    private int _appProcessId;
    private TimeSpan? _scanDelay;
    private string? _workingDirectory;
    private bool _fakeStarter;

    private AppSession(string testName)
    {
        _dataFolder = Path.Combine(Path.GetTempPath(), "gl-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataFolder);

        // Key diagnostics live outside the data folder, so they survive its cleanup (TestResults is git-ignored).
        string logFolder = Path.Combine(BuiltExe.RepoRoot(), "TestResults", "keylog");
        Directory.CreateDirectory(logFolder);
        PruneKeyLogs(logFolder);
        string stem = Path.Combine(
            logFolder, $"{DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)}-{testName}");
        AppKeyLog = stem + ".app.log";
        TestKeyLog = stem + ".test.log";
    }

    /// <summary>How many key log files are kept from earlier sessions (the newest ones).</summary>
    private const int KeyLogsKept = 100; // Two files per session.

    /// <summary>
    /// Deletes all but the newest <see cref="KeyLogsKept"/> files in the key log folder, so runs do
    /// not pile up logs. A file that cannot be deleted (for example still open) is left.
    /// </summary>
    private static void PruneKeyLogs(string logFolder)
    {
        try
        {
            foreach (FileInfo old in new DirectoryInfo(logFolder).GetFiles()
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Skip(KeyLogsKept))
            {
                try
                {
                    old.Delete();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Left for a later session.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Diagnostics housekeeping must never fail a test.
        }
    }

    /// <summary>The app's own key log (GAMESLAUNCHER_TEST_KEYLOG): every key it took, with its thread's modifier state.</summary>
    public string AppKeyLog { get; }

    /// <summary>The app's key log as written so far ("" if it does not exist yet).</summary>
    public string ReadAppKeyLog()
    {
        try
        {
            using var stream = new FileStream(AppKeyLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return "";
        }
    }

    /// <summary>This side's key log: every key posted, and where Win32 had focus then.</summary>
    public string TestKeyLog { get; }

    /// <summary>Appends one line (time, "test", text) to <see cref="TestKeyLog"/>; never throws for IO.</summary>
    public void Log(string text)
    {
        string line = $"{DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)} test {text}{Environment.NewLine}";
        try
        {
            File.AppendAllText(TestKeyLog, line);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Diagnostics must never fail a test.
        }
    }

    /// <summary>The scan gate file (see the scanGate parameter of <see cref="Start"/>), or null when scans are not gated.</summary>
    public string? ScanGateFile { get; private set; }

    private DateTime? _scanGateReleasedAt;

    /// <summary>Lets every held scan end (and later scans run straight through): creates the gate file.</summary>
    public void ReleaseScanGate()
    {
        string gate = ScanGateFile ?? throw new InvalidOperationException("This session was started without scanGate: true.");
        File.WriteAllText(gate, "released");
        _scanGateReleasedAt = DateTime.Now;
        Log("scan gate released");
    }

    /// <summary>
    /// For failure messages: whether the test released the gate, and the app's own gate lines
    /// (waiting, released after N ms, or TIMED OUT after 60 s).
    /// </summary>
    public string DescribeScanGate()
    {
        string released = _scanGateReleasedAt is { } at
            ? $"the test released the gate at {at.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)}"
            : "the test has not released the gate";
        string[] appLines = ReadAppKeyLog()
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line.Contains("scan gate:", StringComparison.Ordinal))
            .ToArray();
        return $"Scan gate: {released}; app: {(appLines.Length == 0 ? "(no gate lines)" : string.Join(" | ", appLines))}.";
    }

    /// <summary>True when the app logged that a scan gave up waiting for the gate (60 s).</summary>
    public bool ScanGateTimedOut() => ReadAppKeyLog().Contains("scan gate: TIMED OUT", StringComparison.Ordinal);

    public Window Window { get; private set; } = null!;

    /// <summary>The app's data folder (library.json and settings.json), for checking what it saved.</summary>
    public string DataFolder => _dataFolder;

    public ListBox GamesList => FindByAutomationId("gamesList", "games list").AsListBox();

    public TextBox FilterBox => FindByAutomationId("filterBox", "filter box").AsTextBox();

    public AutomationElement StatusBar => FindByAutomationId("statusStrip", "status bar");

    /// <summary>
    /// The status bar's text, as a screen reader reads it with NVDA+End: the name of the status
    /// strip's static-text child through MSAA (IAccessible on the strip's window). Observed on the
    /// hidden desktop: a UIA3 client sees the StatusStrip with no children, while MSAA has the label
    /// as child 1 (role 41, static text) named with its text. A UIA Text descendant is used only as
    /// a fallback. Waits briefly; on failure the message carries the UIA and MSAA dumps.
    /// </summary>
    public string StatusText =>
        TryReadStatusText(ShortWait)
        ?? throw new AssertFailedException(
            "The status text was not found: no MSAA static-text child of the status strip window and no " +
            $"UIA Text element under the status bar within {ShortWait.TotalSeconds} seconds. " +
            $"Status bar Name: '{SafeName(StatusBar)}'. " +
            $"UIA raw-view subtree of the status bar:{Environment.NewLine}{DumpTree(StatusBar)}{Environment.NewLine}" +
            $"MSAA children of the status bar window: {DescribeMsaaChildren(StatusBar)}");

    /// <summary>The status label's text (MSAA first, then UIA), or null if neither has it within the wait.</summary>
    private string? TryReadStatusText(TimeSpan wait)
    {
        string? text = null;
        WaitUntil(
            () =>
            {
                AutomationElement bar = StatusBar;
                text = ReadMsaaStaticText(bar)
                    ?? bar.FindFirstDescendant(cf => cf.ByControlType(ControlType.Text))?.Name;
                return text is not null;
            },
            wait);
        return text;
    }

    /// <summary>The name of the first MSAA static-text child of the element's window, or null.</summary>
    private string? ReadMsaaStaticText(AutomationElement element)
    {
        try
        {
            IAccessibleHead? accessible = MsaaOf(element);
            if (accessible is null)
            {
                return null;
            }

            int count = accessible.get_accChildCount();
            for (int id = 1; id <= count; id++)
            {
                if (accessible.get_accRole(id) is int role && role == RoleSystemStaticText)
                {
                    return accessible.get_accName(id) ?? "";
                }
            }

            return null;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            return null;
        }
    }

    /// <summary>MSAA's IAccessible for the element's own window (checked to belong to the app), or null.</summary>
    private IAccessibleHead? MsaaOf(AutomationElement element)
    {
        IntPtr hwnd = AppWindowHandle(element);
        Guid iid = IidIAccessible;
        int hr = AccessibleObjectFromWindow(hwnd, ObjIdClient, ref iid, out IAccessibleHead? accessible);
        return hr == 0 ? accessible : null;
    }

    /// <summary>
    /// The status bar text read just after the notification listener was registered. The app sets
    /// the status bar before raising the matching notification, on its UI thread, so if this does
    /// not yet hold a message, that message's notification cannot have been raised before the
    /// test was listening.
    /// </summary>
    /// <remarks>Null when the status label could not be read then (the test that needs it reports why).</remarks>
    public string? StatusTextWhenListening { get; private set; }

    /// <summary>Every UI Automation notification the app has raised since the test started listening, in order.</summary>
    public IReadOnlyList<string> Notifications => _notifications.ToArray();

    /// <summary>Where copies of TestGame started by the app record their starts.</summary>
    private string LaunchesFile => Path.Combine(_dataFolder, "launches.txt");

    /// <summary>
    /// Every start of a TestGame copy so far, in order, as the started program itself recorded it:
    /// its own path, the working folder it was started in, and its arguments.
    /// </summary>
    public IReadOnlyList<RecordedLaunch> Launches
    {
        get
        {
            string[] lines;
            try
            {
                using var stream = new FileStream(LaunchesFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);
                lines = reader.ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return [];
            }
            catch (IOException)
            {
                return []; // Being written; the caller's wait polls again.
            }

            return lines
                .Select(line => line.Split('\t'))
                .Where(parts => parts.Length == 3)
                .Select(parts => new RecordedLaunch(parts[0], parts[1], parts[2]))
                .ToArray();
        }
    }

    /// <summary>
    /// The file the app logs its starts to instead of starting anything, when the session was started
    /// with fakeStarter: true (GAMESLAUNCHER_TEST_STARTER_LOG); null otherwise.
    /// </summary>
    public string? StarterLogFile => _fakeStarter ? Path.Combine(_dataFolder, "starter.log") : null;

    /// <summary>
    /// Every start the app asked for so far, in order, as its test starter logged it (nothing was
    /// started). Empty when nothing was asked for yet.
    /// </summary>
    public IReadOnlyList<LoggedStart> StarterLog
    {
        get
        {
            string file = StarterLogFile ?? throw new InvalidOperationException("This session was started without fakeStarter: true.");
            string[] lines;
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);
                lines = reader.ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return [];
            }
            catch (IOException)
            {
                return []; // Being written; the caller's wait polls again.
            }

            return lines
                .Select(line => line.Split('\t'))
                .Where(parts => parts.Length == 4)
                .Select(parts => new LoggedStart(parts[0], parts[1], parts[2], parts[3] == "shell"))
                .ToArray();
        }
    }

    /// <summary>The main window's state (normal, minimised or maximised) through the UIA Window pattern.</summary>
    public WindowVisualState MainWindowState => Window.Patterns.Window.Pattern.WindowVisualState.Value;

    /// <summary>
    /// Expands a submenu item through the UIA ExpandCollapse pattern and returns its items, waiting
    /// for them: first as children of the item (or of a Menu under it), otherwise from the app's
    /// top-level Menu elements, taking the one that does not hold the submenu item itself (that is
    /// its parent's drop-down).
    /// </summary>
    public AutomationElement[] ExpandSubmenu(AutomationElement submenuItem)
    {
        submenuItem.Patterns.ExpandCollapse.Pattern.Expand();
        string parentName = submenuItem.Name;
        AutomationElement[] items = [];
        bool found = WaitUntil(() =>
        {
            items = SubmenuItems(submenuItem, parentName);
            return items.Length > 0;
        });
        if (!found)
        {
            throw new AssertFailedException(
                $"After UIA Expand on the '{parentName}' submenu no items appeared. Top-level elements of the app:" +
                Environment.NewLine + string.Join(Environment.NewLine, AppTopLevelElements().Select(DumpTree)));
        }

        return items;
    }

    private AutomationElement[] SubmenuItems(AutomationElement submenuItem, string parentName)
    {
        AutomationElement[] Items(AutomationElement parent) =>
            parent.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem));

        AutomationElement[] direct = Items(submenuItem);
        if (direct.Length > 0)
        {
            return direct;
        }

        AutomationElement? dropDown = submenuItem.FindFirstChild(cf => cf.ByControlType(ControlType.Menu));
        if (dropDown is not null && Items(dropDown) is { Length: > 0 } nested)
        {
            return nested;
        }

        foreach (AutomationElement topLevel in AppTopLevelElements())
        {
            if (topLevel.Properties.ControlType.ValueOrDefault == ControlType.Menu
                && Items(topLevel) is { Length: > 0 } own
                && !own.Any(i => i.Name == parentName))
            {
                return own;
            }
        }

        return [];
    }

    /// <summary>Starts the app with these games in library.json (and settings in settings.json).</summary>
    /// <param name="settings">
    /// The settings to save; when null, the defaults but with scanning on open turned OFF, so a test
    /// sees exactly the games it gave unless it asks for a scan.
    /// </param>
    /// <param name="gamesRoot">The games folder to record; a new empty temporary folder when null.</param>
    /// <param name="scanDelay">
    /// Test-only wait the app adds to every scan (GAMESLAUNCHER_TEST_SCAN_DELAY_MS), so a test can act
    /// while a scan is still running.
    /// </param>
    /// <param name="prepareDataFolder">
    /// Called with the data folder after library.json and settings.json are written and before the
    /// app starts, for example to damage a file.
    /// </param>
    /// <param name="scanGate">
    /// True: every scan stays running until the test calls <see cref="ReleaseScanGate"/>
    /// (GAMESLAUNCHER_TEST_SCAN_GATE; the app gives up after 60 s and logs it). Use this, not a
    /// longer <paramref name="scanDelay"/>, whenever the test's order depends on a scan still running.
    /// </param>
    public static AppSession Start(
        IEnumerable<Game>? games = null,
        Settings? settings = null,
        string? gamesRoot = null,
        TimeSpan? scanDelay = null,
        Action<string>? prepareDataFolder = null,
        bool scanGate = false,
        bool fakeStarter = false,
        [CallerMemberName] string testName = "")
    {
        var session = new AppSession(testName) { _scanDelay = scanDelay, _fakeStarter = fakeStarter };
        if (scanGate)
        {
            session.ScanGateFile = Path.Combine(session._dataFolder, "scan-gate");
        }

        try
        {
            if (gamesRoot is null)
            {
                gamesRoot = Path.Combine(session._dataFolder, "games");
                Directory.CreateDirectory(gamesRoot);
            }

            // The store refuses to save what it has not loaded first (the folder is new, so both are empty).
            var store = new LibraryStore(session._dataFolder);
            store.LoadLibrary();
            store.SaveLibrary(new Library { GamesRoot = gamesRoot, Games = games?.ToList() ?? [] });
            store.LoadSettings();
            store.SaveSettings(settings ?? new Settings { ScanOnOpen = false });
            prepareDataFolder?.Invoke(session._dataFolder);

            session.Launch();
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Starts the app with library.json (and, if given, settings.json) holding exactly this text,
    /// for example broken JSON.
    /// </summary>
    /// <param name="workingDirectory">The app's working directory; the test process's own when null.</param>
    public static AppSession StartWithRawFiles(
        string libraryJson,
        string? settingsJson = null,
        string? workingDirectory = null,
        [CallerMemberName] string testName = "")
    {
        var session = new AppSession(testName) { _workingDirectory = workingDirectory };
        try
        {
            File.WriteAllText(Path.Combine(session._dataFolder, "library.json"), libraryJson);
            if (settingsJson is not null)
            {
                File.WriteAllText(Path.Combine(session._dataFolder, "settings.json"), settingsJson);
            }

            session.Launch();
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    /// <summary>
    /// A game as the scanner would store it: never confirmed by a scan. Ok (or Missing) means one
    /// program was found; NeedsConfirmation means several were (a second, Setup.exe, is listed).
    /// <paramref name="confirmed"/> is for a game whose program the user has chosen; a test that gives
    /// an Ok game several candidate programs must pass it, or the fixture is one no scan produces.
    /// </summary>
    public static Game MakeGame(string name, GameStatus status = GameStatus.Ok, string? notes = null, bool confirmed = false)
    {
        if (confirmed && status == GameStatus.NeedsConfirmation)
        {
            throw new ArgumentException("A confirmed game never needs confirming.", nameof(confirmed));
        }

        string exe = name + ".exe";
        return new Game
        {
            Id = Guid.NewGuid(),
            DisplayName = name,
            NameKey = name.ToLowerInvariant(),
            FolderPath = name,
            Entries = [new LaunchEntry(name, exe)],
            CandidateExes = status == GameStatus.NeedsConfirmation ? [exe, "Setup.exe"] : [exe],
            Notes = notes,
            Status = status,
            Confirmed = confirmed,
        };
    }

    /// <summary>Sets the filter text through the Value pattern (never by typing).</summary>
    public void SetFilter(string text) => FilterBox.Patterns.Value.Pattern.SetValue(text);

    /// <summary>The names of the list's rows, top to bottom.</summary>
    public string[] RowNames() => GamesList.Items.Select(item => item.Name).ToArray();

    /// <summary>The name of the selected row, or null when no row is selected.</summary>
    public string? SelectedRowName() => GamesList.SelectedItem?.Name;

    /// <summary>
    /// True when keyboard focus is on the element or one of its children (a list reports focus on
    /// its selected item). Uses each element's own HasKeyboardFocus, which does not depend on the
    /// window being in the foreground.
    /// </summary>
    public static bool HasFocusWithin(AutomationElement element) =>
        element.Properties.HasKeyboardFocus.ValueOrDefault
        || element.FindAllChildren().Any(child => child.Properties.HasKeyboardFocus.ValueOrDefault);

    /// <summary>
    /// Waits until UIA reports keyboard focus within the element. On failure the message says that
    /// it is UIA's HasKeyboardFocus that was false, and where Win32 (GetGUIThreadInfo on the app's
    /// UI thread) says focus actually is, so an app bug and a UIA reporting problem look different.
    /// </summary>
    public void AssertFocusWithin(Func<AutomationElement> element, string what, string expectation)
    {
        if (!WaitUntil(() => HasFocusWithin(element())))
        {
            throw new AssertFailedException(
                $"{expectation} UIA HasKeyboardFocus stayed false for the {what} and its children " +
                $"for {ShortWait.TotalSeconds} seconds. {DescribeWin32Focus()}");
        }
    }

    /// <summary>Moves focus with UIA SetFocus (element.Focus()), failing with a plain message if UIA refuses.</summary>
    public void FocusByUia(AutomationElement element, string what)
    {
        Log($"UIA SetFocus on the {what}");
        try
        {
            element.Focus();
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException)
        {
            throw new AssertFailedException(
                $"UIA SetFocus (element.Focus()) on the {what} threw {ex.GetType().Name}: {ex.Message}");
        }

        AssertFocusWithin(() => element, what, $"After UIA SetFocus on the {what}, focus should be there.");
    }

    /// <summary>True when Win32 (GetGUIThreadInfo on the app's UI thread) has keyboard focus on the element's own window.</summary>
    public bool Win32FocusIsOn(AutomationElement element)
    {
        IntPtr main = Window.Properties.NativeWindowHandle.ValueOrDefault;
        uint threadId = GetWindowThreadProcessId(main, out _);
        var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        return threadId != 0
            && GetGUIThreadInfo(threadId, ref info)
            && info.Focus != IntPtr.Zero
            && info.Focus == element.Properties.NativeWindowHandle.ValueOrDefault;
    }

    /// <summary>
    /// For failure messages: every top-level window of the app other than the main window (for
    /// example a dialog still open, or an error dialog), as UIA dumps.
    /// </summary>
    public string DescribeOtherAppWindows()
    {
        string[] others = AppTopLevelElements().Where(e => !e.Equals(Window)).Select(DumpTree).ToArray();
        return others.Length == 0 ? "(none)" : string.Join(Environment.NewLine, others);
    }

    /// <summary>Where Win32 says the app's keyboard focus is, for failure messages.</summary>
    public string DescribeWin32Focus()
    {
        try
        {
            IntPtr main = Window.Properties.NativeWindowHandle.ValueOrDefault;
            uint threadId = GetWindowThreadProcessId(main, out _);
            var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
            if (threadId == 0 || !GetGUIThreadInfo(threadId, ref info))
            {
                return "Win32 focus could not be read.";
            }

            string Name(IntPtr hwnd)
            {
                if (hwnd == IntPtr.Zero) return "nothing";
                if (hwnd == FilterBox.Properties.NativeWindowHandle.ValueOrDefault) return "the filter box";
                if (hwnd == GamesList.Properties.NativeWindowHandle.ValueOrDefault) return "the games list";
                if (hwnd == main) return "the main window itself";
                return $"window 0x{hwnd:X} ({DescribeHandle(hwnd)})";
            }

            return $"Win32 (GetGUIThreadInfo) says focus is on {Name(info.Focus)}, " +
                $"and the active window is {Name(info.Active)}. Key logs: {AppKeyLog} and {TestKeyLog}";
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or AssertFailedException)
        {
            return $"Win32 focus could not be described ({ex.Message}).";
        }
    }

    /// <summary>For failure messages: the UIA element of an app window handle (type, name, AutomationId, class).</summary>
    private string DescribeHandle(IntPtr hwnd)
    {
        try
        {
            return Describe(_automation.FromHandle(hwnd));
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ArgumentException)
        {
            return $"UIA could not describe it: {ex.Message}";
        }
    }

    /// <summary>Polls the condition until it is true or the timeout passes.</summary>
    public static bool WaitUntil(Func<bool> condition, TimeSpan? timeout = null)
    {
        var clock = Stopwatch.StartNew();
        TimeSpan limit = timeout ?? ShortWait;
        while (true)
        {
            if (condition())
            {
                return true;
            }

            if (clock.Elapsed > limit)
            {
                return false;
            }

            Thread.Sleep(50);
        }
    }

    /// <summary>
    /// Posts one typed character (WM_CHAR only) to the element's own window, as the keyboard
    /// would deliver it after translation, for example a letter for a list's type-ahead.
    /// Same process check as <see cref="PressKey"/>.
    /// </summary>
    public void TypeChar(AutomationElement target, char character)
    {
        IntPtr hwnd = AppWindowHandle(target);
        LogPost("WM_CHAR", hwnd, $"'{character}'", 1);
        Post(hwnd, WmChar, character, 1);
    }

    /// <summary>
    /// Test log line before a post: what is posted where, and the app UI thread's Win32 state
    /// (GetGUIThreadInfo: focus, active window, menu-mode flags) and the target window's state.
    /// The app thread's own modifier state can only be read inside the app; its log has it.
    /// </summary>
    private void LogPost(string message, IntPtr hwnd, string key, nint lParam)
    {
        string thread;
        try
        {
            uint threadId = GetWindowThreadProcessId(hwnd, out _);
            var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
            thread = threadId != 0 && GetGUIThreadInfo(threadId, ref info)
                ? $"app thread {threadId}: focus 0x{info.Focus:X}, active 0x{info.Active:X}, capture 0x{info.Capture:X}, " +
                  $"menu owner 0x{info.MenuOwner:X}, flags 0x{info.Flags:X} (4 = menu mode, 8 = system menu, 16 = popup menu)"
                : "app thread info unreadable";
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            thread = $"app thread info unreadable ({ex.Message})";
        }

        Log($"posting {message} {key} lParam=0x{(long)lParam:X8} to 0x{hwnd:X} (enabled={IsWindowEnabled(hwnd)}, " +
            $"visible={IsWindowVisible(hwnd)}); {thread}");
    }

    /// <summary>
    /// Posts a key press (WM_KEYDOWN then WM_KEYUP) to the element's own window. The app's message
    /// loop handles it as it would typed input, so Tab, Escape and Enter handling run, but nothing
    /// reaches the input desktop. With <paramref name="alt"/> it posts WM_SYSKEYDOWN, WM_SYSCHAR
    /// and WM_SYSKEYUP, as Alt plus a letter produces.
    /// </summary>
    /// <param name="systemKey">
    /// Posts WM_SYSKEYDOWN and WM_SYSKEYUP (no Alt context code, no character), as a real keyboard
    /// sends F10 with or without Shift. Ignored with <paramref name="alt"/>.
    /// </param>
    public void PressKey(AutomationElement target, VirtualKeyShort key, bool alt = false, bool systemKey = false)
    {
        IntPtr hwnd = AppWindowHandle(target);
        uint vk = (uint)key;
        uint scanCode = MapVirtualKeyW(vk, MapvkVkToVsc);
        uint downBits = 1 | (scanCode << 16) | (alt ? ContextCodeAlt : 0);
        nint down = (nint)downBits;
        nint up = (nint)(downBits | PreviousStateDown | TransitionUp);

        LogPost(
            alt ? "WM_SYSKEYDOWN/WM_SYSCHAR/WM_SYSKEYUP" : systemKey ? "WM_SYSKEYDOWN/WM_SYSKEYUP" : "WM_KEYDOWN/WM_KEYUP",
            hwnd, $"{key} (vk 0x{vk:X2})", down);
        if (alt)
        {
            Post(hwnd, WmSysKeyDown, vk, down);
            Post(hwnd, WmSysChar, char.ToLowerInvariant((char)vk), down);
            Post(hwnd, WmSysKeyUp, vk, up);
        }
        else if (systemKey)
        {
            Post(hwnd, WmSysKeyDown, vk, down);
            Post(hwnd, WmSysKeyUp, vk, up);
        }
        else
        {
            Post(hwnd, WmKeyDown, vk, down);
            Post(hwnd, WmKeyUp, vk, up);
        }
    }

    /// <summary>
    /// Posts a key pressed with Ctrl and/or Shift (for example Ctrl+R or Shift+F10) to the element's
    /// own window. Posted keys never change the app thread's key state, so first the app's registered
    /// chord message is posted to the same window (process-checked): the app's test filter then holds
    /// exactly these modifiers in its own thread's key state for this key-down, and clears them at its
    /// key-up. No input is sent anywhere.
    /// </summary>
    /// <param name="systemKey">As in <see cref="PressKey"/>: WM_SYSKEYDOWN/WM_SYSKEYUP, as a real keyboard sends F10.</param>
    public void PressChord(AutomationElement target, VirtualKeyShort key, bool ctrl = false, bool shift = false, bool systemKey = false)
    {
        IntPtr hwnd = AppWindowHandle(target);
        uint message = RegisterWindowMessageW(ChordMessageName);
        if (message == 0)
        {
            throw new InvalidOperationException($"RegisterWindowMessage failed with error {Marshal.GetLastPInvokeError()}.");
        }

        nuint chord = (ctrl ? ChordCtrl : 0) | (shift ? ChordShift : 0);
        Log($"posting the chord message ({(ctrl ? "Ctrl " : "")}{(shift ? "Shift" : "")}) to 0x{hwnd:X}");
        Post(hwnd, message, chord, 0);
        PressKey(target, key, systemKey: systemKey);
    }

    /// <summary>
    /// Every open UIA Menu element of the app outside the menu bar: the top-level ones of its process,
    /// then the children of the main window. Observed (Task 16, hidden desktop): an open
    /// ContextMenuStrip (owned by the main window) is a Menu CHILD of the main window, not a
    /// top-level element; both places are searched, in case that differs elsewhere.
    /// </summary>
    private AutomationElement[] OpenMenus()
    {
        IEnumerable<AutomationElement> topLevel = AppTopLevelElements()
            .Where(e => e.Properties.ControlType.ValueOrDefault == ControlType.Menu);
        AutomationElement[] inWindow;
        try
        {
            inWindow = Window.FindAllChildren(cf => cf.ByControlType(ControlType.Menu));
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            inWindow = [];
        }

        return topLevel.Concat(inWindow).ToArray();
    }

    /// <summary>
    /// Waits for an open context menu of the app (a UIA Menu element with items, top-level or a child
    /// of the main window, see <see cref="OpenMenus"/>) and returns it with its items, in order.
    /// </summary>
    public (AutomationElement Menu, AutomationElement[] Items) WaitForContextMenu()
    {
        AutomationElement? menu = null;
        AutomationElement[] items = [];
        string how = "";
        bool found = WaitUntil(() =>
        {
            foreach ((AutomationElement candidate, string where) in OpenMenus().Select(m => (m, "in the UIA tree"))
                .Concat(MenusByWindowHandle().Select(m => (m, "only by its window handle (UIA FromHandle), not in the UIA tree"))))
            {
                items = candidate.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem));
                if (items.Length > 0)
                {
                    menu = candidate;
                    how = where;
                    return true;
                }
            }

            return false;
        });
        if (!found)
        {
            throw new AssertFailedException(
                "No context menu (a Menu with items, top-level, a child of the main window, or by window handle) of the app appeared. " +
                $"Visible Win32 windows of the app: {DescribeVisibleAppWindows()}{Environment.NewLine}Top-level elements of the app:" +
                Environment.NewLine + string.Join(Environment.NewLine, AppTopLevelElements().Select(DumpTree)) +
                Environment.NewLine + DescribeWin32Focus());
        }

        // A diagnostic finding, not a failure: whether UIA clients that walk the tree can see the menu.
        Log($"context menu found {how}; visible Win32 windows of the app: {DescribeVisibleAppWindows()}");
        ContextMenuFoundInTree = how == "in the UIA tree";
        return (menu!, items);
    }

    /// <summary>Whether the last <see cref="WaitForContextMenu"/> found the menu in the UIA tree (false: only by its window handle).</summary>
    public bool ContextMenuFoundInTree { get; private set; }

    /// <summary>
    /// UIA Menu elements of the app's visible Win32 top-level windows other than the main window,
    /// asked for by handle (UIA FromHandle), whether or not the UIA tree lists them. Observed (Task 16,
    /// Shift+F10 test after 9444859): an open context menu that WinForms and Win32 both reported
    /// visible was missing from the UIA tree under the main window.
    /// </summary>
    private AutomationElement[] MenusByWindowHandle()
    {
        var menus = new List<AutomationElement>();
        foreach (IntPtr hwnd in VisibleAppWindows())
        {
            try
            {
                AutomationElement element = _automation.FromHandle(hwnd);
                if (element.Properties.ControlType.ValueOrDefault == ControlType.Menu)
                {
                    menus.Add(element);
                }
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or ArgumentException)
            {
                // A window that closed meanwhile.
            }
        }

        return menus.ToArray();
    }

    /// <summary>The app's visible Win32 top-level windows, other than its main window.</summary>
    private List<IntPtr> VisibleAppWindows()
    {
        var found = new List<IntPtr>();
        IntPtr main = Window.Properties.NativeWindowHandle.ValueOrDefault;
        EnumWindows(
            (hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out uint processId);
                if (processId == (uint)_appProcessId && hwnd != main && IsWindowVisible(hwnd))
                {
                    found.Add(hwnd);
                }

                return true;
            },
            IntPtr.Zero);
        return found;
    }

    /// <summary>For logs and failure messages: each visible window of the app (handle, class, and its UIA element).</summary>
    private string DescribeVisibleAppWindows()
    {
        List<IntPtr> windows = VisibleAppWindows();
        if (windows.Count == 0)
        {
            return "(none)";
        }

        return string.Join("; ", windows.Select(hwnd =>
        {
            var className = new System.Text.StringBuilder(256);
            _ = GetClassNameW(hwnd, className, className.Capacity);
            return $"0x{hwnd:X} class={className} UIA: {DescribeHandle(hwnd)}";
        }));
    }

    /// <summary>
    /// True when no menu of the app is open: no UIA Menu element in the tree (see <see cref="OpenMenus"/>)
    /// and none among its visible windows by handle.
    /// </summary>
    public bool NoMenuOpen() => OpenMenus().Length == 0 && MenusByWindowHandle().Length == 0;

    /// <summary>
    /// True when the game commands context menu (AutomationId "gameContextMenu") is open, found in the
    /// UIA tree or by window handle (see <see cref="WaitForContextMenu"/>).
    /// </summary>
    public bool GameContextMenuOpen() =>
        OpenMenus().Concat(MenusByWindowHandle()).Any(menu =>
        {
            try
            {
                return menu.Properties.AutomationId.ValueOrDefault == "gameContextMenu";
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                return false; // A menu that closed meanwhile.
            }
        });

    /// <summary>How many lines of the app's key log contain this text (ordinal).</summary>
    public int AppKeyLogLines(string text) =>
        ReadAppKeyLog().Split('\n').Count(line => line.Contains(text, StringComparison.Ordinal));

    /// <summary>
    /// Invokes the button with this name in one of the app's windows (for example Yes in a message box)
    /// through the UIA Invoke pattern, on a worker thread, so a modal step after it cannot hang the test.
    /// </summary>
    public void InvokeButton(Window window, string name)
    {
        AutomationElement? button = null;
        if (!WaitUntil(() => (button = window.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName(name)))) is not null))
        {
            throw new AssertFailedException($"The window '{window.Title}' has no button '{name}'. Its UIA tree:{Environment.NewLine}{DumpTree(window)}");
        }

        AutomationElement found = button!;
        Log($"UIA Invoke on '{name}' in '{window.Title}'");
        _menuInvokes.Add(Task.Run(() => found.Patterns.Invoke.Pattern.Invoke()));
    }

    /// <summary>The names of every Text element in the window (a message box's message is one), joined by spaces.</summary>
    public static string WindowText(Window window) =>
        string.Join(" ", window.FindAllDescendants(cf => cf.ByControlType(ControlType.Text)).Select(t => t.Name));

    /// <summary>
    /// True when the app was started with its key isolation on (GAMESLAUNCHER_TEST_ISOLATE_KEYS=1),
    /// which is always, unless the test process has GAMESLAUNCHER_UITEST_DISABLE_KEY_ISOLATION=1.
    /// </summary>
    public bool KeyIsolation { get; private set; }

    /// <summary>
    /// Test hook: makes the app's UI thread believe this modifier (SHIFT, CONTROL or ALT)
    /// is held, as a modifier stuck in its key state would look. Sends the app's registered
    /// test message to its own main window (process-checked) with SendMessageTimeout; the app sets
    /// the key in its own thread's key state with SetKeyboardState. No input is sent anywhere.
    /// Fails unless the app reports the key as held afterwards.
    /// </summary>
    public void HoldModifierInApp(VirtualKeyShort modifier)
    {
        IntPtr hwnd = AppWindowHandle(Window);
        uint message = RegisterWindowMessageW(HoldModifierMessageName);
        if (message == 0)
        {
            throw new InvalidOperationException($"RegisterWindowMessage failed with error {Marshal.GetLastPInvokeError()}.");
        }

        Log($"test hook: asking the app to hold {modifier} (sent to 0x{hwnd:X})");
        IntPtr sent = SendMessageTimeoutW(hwnd, message, (nuint)(uint)modifier, 0, SmtoAbortIfHung, 5000, out nuint result);
        if (sent == IntPtr.Zero || result != 1)
        {
            throw new AssertFailedException(
                $"The app did not mark {modifier} as held (SendMessageTimeout returned {sent}, result {result}, " +
                $"error {Marshal.GetLastPInvokeError()}), so this test could not set up a stuck modifier. " +
                $"Key logs: {AppKeyLog} and {TestKeyLog}");
        }
    }

    public void Dispose()
    {
        Log("test over: closing the app");
        try
        {
            if (_app is not null)
            {
                AppWindows.CloseOrKill(_app, Window);
            }
        }
        finally
        {
            // A menu Invoke still waiting for its dialog ends with an error once the app is gone;
            // observe it so it is not reported as an unobserved task exception.
            foreach (Task invoke in _menuInvokes)
            {
                _ = invoke.ContinueWith(t => t.Exception, TaskScheduler.Default);
            }

            try
            {
                _notificationHandler?.Dispose();
                _app?.Dispose();
                _automation.Dispose();
            }
            finally
            {
                try
                {
                    Directory.Delete(_dataFolder, recursive: true);
                }
                catch (IOException)
                {
                    // A leftover temp folder is harmless.
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }

    /// <summary>The app's menu bar (the MenuStrip, AutomationId "menuBar").</summary>
    public AutomationElement MenuBar => FindByAutomationId("menuBar", "menu bar");

    /// <summary>The menu bar's top-level menu with this name (without the '&amp;').</summary>
    public MenuItem TopMenu(string name) =>
        MenuBar.FindFirstChild(cf => cf.ByControlType(ControlType.MenuItem).And(cf.ByName(name)))?.AsMenuItem()
        ?? throw new AssertFailedException(
            $"The menu '{name}' was not found in the menu bar. UIA raw-view subtree of the menu bar:" +
            $"{Environment.NewLine}{DumpTree(MenuBar)}");

    /// <summary>
    /// Opens a top-level menu through the UIA ExpandCollapse pattern (no input is sent) and returns
    /// the items of its drop-down, in order, each once, waiting for them to appear. The items are
    /// looked for, in this order: as children of the menu item; as children of a Menu (the
    /// drop-down) under the menu item; as children of a Menu that is a top-level element of the
    /// app's process. Only the first place that has items is used, so an item UIA shows in two
    /// places is not counted twice.
    /// </summary>
    public AutomationElement[] ExpandMenu(string name)
    {
        MenuItem menu = TopMenu(name);
        menu.Patterns.ExpandCollapse.Pattern.Expand();
        AutomationElement[] items = [];
        bool found = WaitUntil(() =>
        {
            items = DropDownItems(menu);
            return items.Length > 0;
        });
        if (!found)
        {
            throw new AssertFailedException(
                $"After UIA Expand on the '{name}' menu no menu items appeared.{Environment.NewLine}{DescribeMenu(name)}");
        }

        return items;
    }

    private AutomationElement[] DropDownItems(AutomationElement menu)
    {
        AutomationElement[] Items(AutomationElement parent) =>
            parent.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem));

        AutomationElement[] direct = Items(menu);
        if (direct.Length > 0)
        {
            return direct;
        }

        AutomationElement? dropDown = menu.FindFirstChild(cf => cf.ByControlType(ControlType.Menu));
        if (dropDown is not null && Items(dropDown) is { Length: > 0 } nested)
        {
            return nested;
        }

        foreach (AutomationElement topLevel in AppTopLevelElements())
        {
            if (topLevel.Properties.ControlType.ValueOrDefault == ControlType.Menu && Items(topLevel) is { Length: > 0 } own)
            {
                return own;
            }
        }

        return [];
    }

    /// <summary>
    /// For failure messages: the UIA subtree of a top-level menu and of every top-level element of
    /// the app's process other than the main window (where a drop-down may live).
    /// </summary>
    public string DescribeMenu(string name)
    {
        var parts = new List<string> { $"Subtree of the '{name}' menu:", DumpTree(TopMenu(name)) };
        foreach (AutomationElement topLevel in AppTopLevelElements())
        {
            if (!topLevel.Equals(Window))
            {
                parts.Add("Top-level element of the app:");
                parts.Add(DumpTree(topLevel));
            }
        }

        return string.Join(Environment.NewLine, parts);
    }

    /// <summary>Every UIA child of the desktop that belongs to the app's process, of any control type.</summary>
    private AutomationElement[] AppTopLevelElements()
    {
        try
        {
            return _automation.GetDesktop().FindAllChildren(cf => cf.ByProcessId(_appProcessId));
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return [];
        }
    }

    /// <summary>Closes a top-level menu through the UIA ExpandCollapse pattern.</summary>
    public void CollapseMenu(string name)
    {
        MenuItem menu = TopMenu(name);
        if (menu.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.ValueOrDefault != ExpandCollapseState.Collapsed)
        {
            menu.Patterns.ExpandCollapse.Pattern.Collapse();
        }
    }

    /// <summary>
    /// Opens a dialog from a menu command: expands the menu, invokes the item through the UIA Invoke
    /// pattern, and waits for the dialog window (by AutomationId). The app queues its dialogs with
    /// BeginInvoke, so Invoke returns at once; it still runs on a worker thread, so a regression
    /// that runs a dialog inside the call cannot hang the test thread.
    /// </summary>
    public Window OpenDialogFromMenu(string menuName, string itemName, string dialogAutomationId)
    {
        InvokeMenuItem(menuName, itemName);
        var clock = Stopwatch.StartNew();
        Window dialog = WaitForDialog(dialogAutomationId);
        Log($"dialog '{dialogAutomationId}' found {clock.ElapsedMilliseconds} ms after the Invoke");
        return dialog;
    }

    /// <summary>
    /// Expands the menu and invokes the item through the UIA Invoke pattern on a worker thread, without
    /// waiting for what it opens (for example a standard Open dialog, found by its title).
    /// </summary>
    public void InvokeMenuItem(string menuName, string itemName)
    {
        var clock = Stopwatch.StartNew();
        AutomationElement item = ExpandMenu(menuName).FirstOrDefault(i => i.Name == itemName)
            ?? throw new AssertFailedException($"The '{menuName}' menu has no item '{itemName}'.");
        _menuInvokes.Add(Task.Run(() => item.Patterns.Invoke.Pattern.Invoke()));
        Log($"menu '{menuName}' > '{itemName}': expanded and Invoke queued in {clock.ElapsedMilliseconds} ms");
    }

    /// <summary>Per-call UIA timeout while looking for dialogs, so one stuck call cannot use up the wait.</summary>
    private static readonly TimeSpan DialogSearchCallTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Waits for the app's dialog with this AutomationId: first among the desktop's children that
    /// belong to the app's process, then as a child of the main window, then as a Window anywhere
    /// below the app's top-level windows. UIA puts an owned window under its owner, so a dialog
    /// opened from another dialog (owner: that dialog) is a grandchild of the main window.
    /// Each UIA call has a short timeout; a timed-out call (COMException) is retried until the
    /// overall wait ends, and the last error is reported.
    /// </summary>
    public Window WaitForDialog(string automationId)
    {
        Window? dialog = null;
        string lastError = "none";
        WithShortUiaTimeouts(() => WaitUntil(
            () =>
            {
                try
                {
                    dialog = FindDialog(automationId);
                }
                catch (COMException ex)
                {
                    lastError = $"{ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message}";
                    dialog = null;
                }

                return dialog is not null;
            },
            StartupTimeout));
        return dialog ?? throw new AssertFailedException(
            $"The dialog '{automationId}' did not appear within {StartupTimeout.TotalSeconds} seconds. " +
            $"Last UIA error while searching: {lastError}. Every Window element of the app, at any depth " +
            $"(owner > owned):{Environment.NewLine}{DescribeAppWindows()}{Environment.NewLine}" +
            $"Top-level elements of the app:{Environment.NewLine}" +
            string.Join(Environment.NewLine, AppTopLevelElements().Select(DumpTree)));
    }

    /// <summary>
    /// For failure messages: every UIA Window element of the app (its top-level elements and any
    /// Window below them, such as owned dialogs), one per line with its path of window names.
    /// </summary>
    public string DescribeAppWindows()
    {
        var lines = new List<string>();
        WithShortUiaTimeouts(() =>
        {
            void Visit(AutomationElement element, string path)
            {
                string here = $"{path}{Describe(element)}";
                lines.Add(here);
                AutomationElement[] owned;
                try
                {
                    owned = element.FindAllChildren(cf => cf.ByControlType(ControlType.Window));
                }
                catch (Exception ex) when (ex is COMException or InvalidOperationException)
                {
                    lines.Add($"{here} > (children unreadable: {ex.Message})");
                    return;
                }

                foreach (AutomationElement child in owned)
                {
                    Visit(child, here + " > ");
                }
            }

            foreach (AutomationElement topLevel in AppTopLevelElements())
            {
                Visit(topLevel, "");
            }
        });
        return lines.Count == 0 ? "(none)" : string.Join(Environment.NewLine, lines);
    }

    /// <summary>True when the dialog with this AutomationId is no longer open (false while UIA cannot tell).</summary>
    public bool DialogClosed(string automationId)
    {
        bool closed = false;
        WithShortUiaTimeouts(() =>
        {
            try
            {
                closed = FindDialog(automationId) is null;
            }
            catch (COMException)
            {
                closed = false;
            }
        });
        return closed;
    }

    private Window? FindDialog(string automationId) =>
        _automation.GetDesktop()
            .FindFirstChild(cf => cf.ByProcessId(_appProcessId).And(cf.ByAutomationId(automationId)))?.AsWindow()
        ?? Window.FindFirstChild(cf => cf.ByAutomationId(automationId))?.AsWindow()
        ?? FindOwnedWindow(automationId);

    /// <summary>A Window with this AutomationId below any of the app's top-level elements (an owned dialog of a dialog), or null.</summary>
    private Window? FindOwnedWindow(string automationId) =>
        FindOwnedWindowWhere(element => element.Properties.AutomationId.ValueOrDefault == automationId);

    /// <summary>
    /// Walks only Window elements: UIA puts an owned window directly under its owner, so a dialog of
    /// a dialog is a Window child of a Window child. A FindFirstDescendant over the whole tree also
    /// walked every list row and, with a standard Open dialog open, the shell's folder view; when the
    /// window was gone (a "closed" check) it walked all of that on every poll, for seconds each time.
    /// </summary>
    private Window? FindOwnedWindowWhere(Func<AutomationElement, bool> match)
    {
        Window? Visit(AutomationElement element, int depth)
        {
            AutomationElement[] windows;
            try
            {
                windows = element.FindAllChildren(cf => cf.ByControlType(ControlType.Window));
            }
            catch (FlaUI.Core.Exceptions.ElementNotAvailableException)
            {
                return null; // This window closed while the walk ran.
            }

            foreach (AutomationElement window in windows)
            {
                if (match(window))
                {
                    return window.AsWindow();
                }
            }

            if (depth >= 4)
            {
                return null;
            }

            foreach (AutomationElement window in windows)
            {
                if (Visit(window, depth + 1) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        foreach (AutomationElement topLevel in AppTopLevelElements())
        {
            if (Visit(topLevel, 0) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Waits for the app's process to end; true when it has.</summary>
    public bool WaitForAppExit(TimeSpan timeout)
    {
        try
        {
            using Process process = Process.GetProcessById(_appProcessId);
            return process.WaitForExit(timeout);
        }
        catch (ArgumentException)
        {
            return true; // Already gone.
        }
    }

    /// <summary>
    /// Like <see cref="WaitForDialog"/>, for a window found by its title (Name), such as a message
    /// box or a standard Windows dialog, which have no AutomationId of the app's.
    /// </summary>
    public Window WaitForWindowNamed(string title)
    {
        Window? found = null;
        string lastError = "none";
        WithShortUiaTimeouts(() => WaitUntil(
            () =>
            {
                try
                {
                    found = FindWindowNamed(title);
                }
                catch (COMException ex)
                {
                    lastError = $"{ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message}";
                    found = null;
                }

                return found is not null;
            },
            StartupTimeout));
        return found ?? throw new AssertFailedException(
            $"The window '{title}' did not appear within {StartupTimeout.TotalSeconds} seconds. " +
            $"Last UIA error while searching: {lastError}. Top-level elements of the app:{Environment.NewLine}" +
            string.Join(Environment.NewLine, AppTopLevelElements().Select(DumpTree)));
    }

    /// <summary>True when the app has no window with this title open (false while UIA cannot tell).</summary>
    public bool WindowNamedClosed(string title)
    {
        bool closed = false;
        WithShortUiaTimeouts(() =>
        {
            try
            {
                closed = FindWindowNamed(title) is null;
            }
            catch (COMException)
            {
                closed = false;
            }
        });
        return closed;
    }

    private Window? FindWindowNamed(string title) =>
        _automation.GetDesktop()
            .FindFirstChild(cf => cf.ByProcessId(_appProcessId).And(cf.ByControlType(ControlType.Window)).And(cf.ByName(title)))?.AsWindow()
        ?? Window.FindFirstChild(cf => cf.ByControlType(ControlType.Window).And(cf.ByName(title)))?.AsWindow()
        ?? FindOwnedWindowNamed(title);

    /// <summary>A Window with this title below any of the app's top-level elements (owned by one of its dialogs), or null.</summary>
    private Window? FindOwnedWindowNamed(string title) =>
        FindOwnedWindowWhere(element => element.Properties.Name.ValueOrDefault == title);

    /// <summary>AutomationId of the File name box in the standard Open dialog (a combo box with an edit of the same id).</summary>
    private const string FileNameBoxId = "1148";

    /// <summary>AutomationId of the standard Open dialog's Open button (IDOK).</summary>
    private const string OpenButtonId = "1";

    /// <summary>
    /// Chooses a file in the app's standard Open dialog with this title, as a user typing its full path
    /// would: sets the File name box through the UIA Value pattern and invokes Open through the Invoke
    /// pattern (on a worker thread, so a modal step after it cannot hang the test thread). No input is
    /// sent; the dialog belongs to the app's own process. Waits for the dialog to close.
    /// </summary>
    public void ChooseFileInOpenDialog(string title, string path)
    {
        var clock = Stopwatch.StartNew();
        Window dialog = WaitForWindowNamed(title);
        Log($"Open dialog '{title}' found in {clock.ElapsedMilliseconds} ms");
        AutomationElement? fileName = null;
        AutomationElement? open = null;
        bool found = WaitUntil(
            () =>
            {
                // The File name combo box is a child of the dialog, its edit a child of the combo box;
                // a whole-tree search would first walk the shell's folder view.
                AutomationElement? combo = dialog.FindFirstChild(cf => cf.ByAutomationId(FileNameBoxId));
                fileName = combo?.FindFirstChild(cf => cf.ByAutomationId(FileNameBoxId).And(cf.ByControlType(ControlType.Edit)))
                    ?? dialog.FindFirstDescendant(cf => cf.ByAutomationId(FileNameBoxId).And(cf.ByControlType(ControlType.Edit)))
                    ?? dialog.FindFirstDescendant(cf => cf.ByAutomationId(FileNameBoxId));
                open = dialog.FindFirstChild(cf => cf.ByAutomationId(OpenButtonId))
                    ?? dialog.FindFirstDescendant(cf => cf.ByAutomationId(OpenButtonId).And(cf.ByControlType(ControlType.Button)));
                return fileName is not null && open is not null;
            },
            StartupTimeout);
        if (!found)
        {
            throw new AssertFailedException(
                $"The Open dialog '{title}' has no File name box (AutomationId {FileNameBoxId}) or Open button " +
                $"(AutomationId {OpenButtonId}). Its UIA tree:{Environment.NewLine}{DumpTree(dialog)}");
        }

        Log($"Open dialog '{title}': UIA SetValue '{path}' on the File name box, then Invoke on Open");
        clock.Restart();
        fileName!.Patterns.Value.Pattern.SetValue(path);
        long setValueMs = clock.ElapsedMilliseconds;
        AutomationElement openButton = open!;
        _menuInvokes.Add(Task.Run(() => openButton.Patterns.Invoke.Pattern.Invoke()));
        if (!WaitUntil(() => WindowNamedClosed(title), StartupTimeout))
        {
            throw new AssertFailedException(
                $"The Open dialog '{title}' stayed open after choosing '{path}'. Every Window element of the app:" +
                $"{Environment.NewLine}{DescribeAppWindows()}");
        }

        Log($"Open dialog '{title}': SetValue took {setValueMs} ms; closed {clock.ElapsedMilliseconds} ms after SetValue began");
    }

    private void WithShortUiaTimeouts(Action action)
    {
        TimeSpan connection = _automation.ConnectionTimeout;
        TimeSpan transaction = _automation.TransactionTimeout;
        _automation.ConnectionTimeout = DialogSearchCallTimeout;
        _automation.TransactionTimeout = DialogSearchCallTimeout;
        try
        {
            action();
        }
        finally
        {
            _automation.ConnectionTimeout = connection;
            _automation.TransactionTimeout = transaction;
        }
    }

    private void Launch()
    {
        string exe = BuiltExe.Find(Path.Combine("src", "GamesLauncher.App"), "GamesLauncher.App.exe");
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        if (_workingDirectory is not null)
        {
            start.WorkingDirectory = _workingDirectory;
        }

        start.Environment[DataPaths.EnvironmentVariable] = _dataFolder;

        // Games the app starts inherit its environment, so copies of TestGame know where to record.
        start.Environment[TestGameOutputVariable] = LaunchesFile;
        if (_scanDelay is { } delay)
        {
            start.Environment[ScanDelayVariable] = ((int)delay.TotalMilliseconds).ToString(CultureInfo.InvariantCulture);
        }

        if (ScanGateFile is { } gate)
        {
            start.Environment[ScanGateVariable] = gate;
        }

        start.Environment[AppKeyLogVariable] = AppKeyLog;

        // The app then starts nothing (no readme, website, folder or game): it logs each start.
        if (StarterLogFile is { } starterLog)
        {
            start.Environment[StarterLogVariable] = starterLog;
        }

        // The app clears held modifiers in its own thread's key state before each posted key, so
        // the owner's real keyboard can never change what a posted key means. Only for checking that
        // a test proves this can it be turned off, from the test process's environment.
        KeyIsolation = Environment.GetEnvironmentVariable(DisableKeyIsolationVariable) != "1";
        start.Environment[IsolateKeysVariable] = KeyIsolation ? "1" : "0";

        _app = Application.Launch(start);
        _appProcessId = _app.ProcessId;
        Log($"started the app, process {_appProcessId}; key isolation {(KeyIsolation ? "on" : "OFF")}");

        // By identity, never Process.MainWindowHandle: that can be another window of the process
        // (seen: the text-input framework's UAC_InputIndicatorOverlayWnd).
        Window = AppWindows.WaitForWindow(_app, _automation, "Audio Games Launcher", "mainForm", StartupTimeout);

        // Registering on the desktop root is refused on a hidden desktop (COMException 0x8007029C),
        // so listen on the main window, as AnnounceProbeTests does. The app raises its startup
        // announcement only after a deliberate delay after Shown, which leaves time to get here;
        // StatusTextWhenListening lets a test prove the announcement had not happened yet.
        _notificationHandler = Window.RegisterNotificationEvent(
            TreeScope.Subtree,
            (_, _, _, displayString, _) => _notifications.Enqueue(displayString));
        // A short read (at most 1 second, inside the app's 1.5 second startup delay). Even if it ran
        // late, the corrupt-library test stays sound: it fails if this text already holds the problem.
        // A missing status label is not fatal here, so tests that do not need it still run and report.
        StatusTextWhenListening = TryReadStatusText(TimeSpan.FromSeconds(1));
    }

    private AutomationElement FindByAutomationId(string automationId, string description) =>
        Window.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
        ?? throw new AssertFailedException(
            $"The {description} (AutomationId '{automationId}') was not found in the main window. " +
            $"UIA raw-view subtree of the window:{Environment.NewLine}{DumpTree(Window)}");

    private const int DumpMaxDepth = 4;
    private const int DumpMaxNodes = 150;

    /// <summary>
    /// A compact, depth-limited dump of the element's UIA raw-view subtree, one node per line:
    /// ControlType "Name" id=AutomationId class=ClassName. For failure messages, so one run shows
    /// exactly what UI Automation exposes.
    /// </summary>
    public string DumpTree(AutomationElement root)
    {
        var lines = new List<string>();
        var walker = _automation.TreeWalkerFactory.GetRawViewWalker();

        void Visit(AutomationElement element, int depth)
        {
            if (lines.Count >= DumpMaxNodes)
            {
                return;
            }

            lines.Add(new string(' ', depth * 2) + Describe(element));
            if (depth >= DumpMaxDepth - 1)
            {
                return;
            }

            AutomationElement? child;
            try
            {
                child = walker.GetFirstChild(element);
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                lines.Add(new string(' ', (depth + 1) * 2) + $"(children unreadable: {ex.Message})");
                return;
            }

            while (child is not null && lines.Count < DumpMaxNodes)
            {
                Visit(child, depth + 1);
                try
                {
                    child = walker.GetNextSibling(child);
                }
                catch (Exception ex) when (ex is COMException or InvalidOperationException)
                {
                    lines.Add(new string(' ', (depth + 1) * 2) + $"(next sibling unreadable: {ex.Message})");
                    child = null;
                }
            }
        }

        Visit(root, 0);
        if (lines.Count >= DumpMaxNodes)
        {
            lines.Add($"(stopped after {DumpMaxNodes} nodes)");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string Describe(AutomationElement element)
    {
        string Read(Func<string> read)
        {
            try
            {
                return read();
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException)
            {
                return "?";
            }
        }

        string type = Read(() => element.Properties.ControlType.ValueOrDefault.ToString());
        string name = Read(() => element.Properties.Name.ValueOrDefault ?? "");
        if (name.Length > 60)
        {
            name = name[..57] + "...";
        }

        string id = Read(() => element.Properties.AutomationId.ValueOrDefault ?? "");
        string className = Read(() => element.Properties.ClassName.ValueOrDefault ?? "");
        return $"{type} \"{name}\" id={id} class={className}";
    }

    /// <summary>
    /// Diagnostic: the MSAA children (name and role number) of the element's window, read with
    /// AccessibleObjectFromWindow, for failure messages.
    /// </summary>
    private string DescribeMsaaChildren(AutomationElement element)
    {
        try
        {
            IAccessibleHead? accessible = MsaaOf(element);
            if (accessible is null)
            {
                return "AccessibleObjectFromWindow failed.";
            }

            int count = accessible.get_accChildCount();
            var parts = new List<string> { $"{count} child(ren)" };
            for (int id = 1; id <= Math.Min(count, 20); id++)
            {
                parts.Add($"[{id}] \"{accessible.get_accName(id)}\" role={accessible.get_accRole(id)}");
            }

            return string.Join("; ", parts);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or InvalidCastException)
        {
            return $"could not be read ({ex.GetType().Name}: {ex.Message}).";
        }
    }

    private static string SafeName(AutomationElement element)
    {
        try
        {
            return element.Properties.Name.ValueOrDefault ?? "";
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return "?";
        }
    }

    /// <summary>The element's window handle, refusing any window outside the app under test.</summary>
    private IntPtr AppWindowHandle(AutomationElement target)
    {
        IntPtr hwnd = target.Properties.NativeWindowHandle.ValueOrDefault;
        if (hwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException($"'{target.Name}' has no window handle to post keys to.");
        }

        GetWindowThreadProcessId(hwnd, out uint processId);
        if (_appProcessId == 0 || processId != (uint)_appProcessId)
        {
            throw new InvalidOperationException(
                $"Refusing to post keys to window 0x{hwnd:X}: it belongs to process {processId}, " +
                $"not to the app under test ({_appProcessId}).");
        }

        return hwnd;
    }

    private static void Post(IntPtr hwnd, uint message, nuint wParam, nint lParam)
    {
        if (!PostMessageW(hwnd, message, wParam, lParam))
        {
            throw new InvalidOperationException(
                $"PostMessage 0x{message:X} failed with error {Marshal.GetLastPInvokeError()}.");
        }
    }

    private const string ScanDelayVariable = "GAMESLAUNCHER_TEST_SCAN_DELAY_MS";

    private const string ScanGateVariable = "GAMESLAUNCHER_TEST_SCAN_GATE";

    /// <summary>Read by the app (TestProcessStarter): the file it logs starts to instead of starting anything.</summary>
    private const string StarterLogVariable = "GAMESLAUNCHER_TEST_STARTER_LOG";

    /// <summary>The app's registered chord message (TestKeyLog.ChordMessageName).</summary>
    private const string ChordMessageName = "GamesLauncher.Test.ChordNextKey";

    private const nuint ChordShift = 1;
    private const nuint ChordCtrl = 2;

    /// <summary>Read by the app (TestKeyLog): the file it writes its key diagnostics to.</summary>
    private const string AppKeyLogVariable = "GAMESLAUNCHER_TEST_KEYLOG";

    /// <summary>Read by the app (TestKeyLog): "1" turns on its key isolation.</summary>
    private const string IsolateKeysVariable = "GAMESLAUNCHER_TEST_ISOLATE_KEYS";

    /// <summary>Read here, from the test process: "1" starts the app without key isolation (only to check a test fails then).</summary>
    public const string DisableKeyIsolationVariable = "GAMESLAUNCHER_UITEST_DISABLE_KEY_ISOLATION";

    /// <summary>The app's registered test message (TestKeyLog.HoldModifierMessageName).</summary>
    private const string HoldModifierMessageName = "GamesLauncher.Test.HoldModifier";

    private const uint SmtoAbortIfHung = 0x0002;

    /// <summary>Read by tests/TestGame: the file it appends one line to per start.</summary>
    private const string TestGameOutputVariable = "GAMESLAUNCHER_TEST_GAME_OUTPUT";

    private const uint WmKeyDown = 0x0100;
    private const uint WmKeyUp = 0x0101;
    private const uint WmChar = 0x0102;
    private const uint WmSysKeyDown = 0x0104;
    private const uint WmSysKeyUp = 0x0105;
    private const uint WmSysChar = 0x0106;
    private const uint MapvkVkToVsc = 0;
    private const uint ContextCodeAlt = 1u << 29;
    private const uint PreviousStateDown = 1u << 30;
    private const uint TransitionUp = 1u << 31;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, nuint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string name);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeoutW(
        IntPtr hWnd, uint msg, nuint wParam, nint lParam, uint flags, uint timeoutMs, out nuint result);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hwnd, System.Text.StringBuilder className, int maxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetGUIThreadInfo(uint threadId, ref GuiThreadInfo info);

    private const uint ObjIdClient = 0xFFFFFFFC;
    private const int RoleSystemStaticText = 0x29;
    private static readonly Guid IidIAccessible = new("618736E0-3C3D-11CF-810C-00AA00389B71");

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(
        IntPtr hwnd, uint objectId, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessibleHead? accessible);

    /// <summary>The first methods of MSAA's IAccessible, in vtable order (only these are called).</summary>
    [ComImport]
    [Guid("618736E0-3C3D-11CF-810C-00AA00389B71")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IAccessibleHead
    {
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object get_accParent();

        int get_accChildCount();

        [return: MarshalAs(UnmanagedType.IDispatch)]
        object get_accChild(object child);

        [return: MarshalAs(UnmanagedType.BStr)]
        string? get_accName(object child);

        [return: MarshalAs(UnmanagedType.BStr)]
        string? get_accValue(object child);

        [return: MarshalAs(UnmanagedType.BStr)]
        string? get_accDescription(object child);

        object get_accRole(object child);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public uint Size;
        public uint Flags;
        public IntPtr Active;
        public IntPtr Focus;
        public IntPtr Capture;
        public IntPtr MenuOwner;
        public IntPtr MoveSize;
        public IntPtr Caret;
        public int CaretLeft;
        public int CaretTop;
        public int CaretRight;
        public int CaretBottom;
    }
}
