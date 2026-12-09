using System.Globalization;
using GamesLauncher.App.Dialogs;
using GamesLauncher.Core.Detection;
using GamesLauncher.Core.Filtering;
using GamesLauncher.Core.Launching;
using GamesLauncher.Core.Model;
using GamesLauncher.Core.Scanning;

namespace GamesLauncher.App;

/// <summary>
/// The main window: a menu bar, a filter box, the list of games and a status bar.
/// Tab order: filter box, then the list (the menu bar and status bar are not tab stops; NVDA reads
/// the status bar with NVDA+End).
/// </summary>
internal sealed partial class MainForm : Form
{
    private readonly Label _filterLabel = new()
    {
        Name = "filterLabel",
        Text = Strings.FilterLabel,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        TabIndex = 0,
    };

    private readonly TextBox _filterBox = new()
    {
        Name = "filterBox",
        AccessibleName = Strings.FilterName,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        TabIndex = 1,
    };

    private readonly ListBox _gamesList = new()
    {
        Name = "gamesList",
        AccessibleName = Strings.GamesListName,
        Dock = DockStyle.Fill,
        IntegralHeight = false,
        TabIndex = 2,
    };

    private readonly ToolStripStatusLabel _statusLabel = new()
    {
        Name = "statusLabel",
        Spring = true,
        TextAlign = ContentAlignment.MiddleLeft,
    };

    private readonly StatusStrip _statusStrip = new()
    {
        Name = "statusStrip",
        TabStop = false,
    };

    /// <summary>How long after Shown the startup announcement is made (see <see cref="TryAnnounceStartup"/>).</summary>
    private const int StartupAnnouncementDelayMs = 1500;

    private readonly Announcer _announcer;
    private readonly FrameEdge _frameEdge;
    private readonly LibraryStore _store;
    private readonly GameLauncher _launcher;
    /// <summary>The game commands of the Game menu (with the real shortcut keys).</summary>
    private GameCommandItems _menuCommands = null!;

    /// <summary>The same commands in the games list's context menu (shortcuts only shown).</summary>
    private GameCommandItems _contextCommands = null!;

    /// <summary>The games list's context menu: the Applications key, Shift+F10 or a right click.</summary>
    private ContextMenuStrip _gameContextMenu = null!;
    private readonly Library _library;
    private readonly string? _loadProblem;
    private readonly bool _firstRun;
    private readonly TimeSpan _testScanDelay;
    private readonly string? _testScanGate;
    private Settings _settings;

    /// <summary>Test-only: the longest a scan waits for its gate file before it ends anyway.</summary>
    public static readonly TimeSpan TestScanGateLimit = TimeSpan.FromSeconds(60);
    private bool _showingNoMatch;

    /// <summary>
    /// The last real game the user had selected. A placeholder row does not replace it, so when
    /// a filter with no match is corrected (or cleared), the same game is selected again.
    /// </summary>
    private Guid? _lastSelectedGameId;

    /// <summary>True while the library has changes that have not been saved yet.</summary>
    private bool _libraryChanged;

    /// <summary>The running scan's cancellation, or null when no scan is running.</summary>
    private CancellationTokenSource? _scanCts;

    /// <summary>The folders the last successful scan skipped, or null before the first scan.</summary>
    private IReadOnlyList<SkippedFolder>? _lastSkipped;

    // Startup announcement: one combined message (load problem and scan-on-open result), made once
    // the startup delay has passed and the scan on open, if any, has finished.
    private System.Windows.Forms.Timer? _startupTimer;
    private bool _startupDelayOver;
    private bool _startupScanRunning;
    private string? _startupScanMessage;
    private bool _startupScanIsError;

    public MainForm(LibraryStore store, GameLauncher launcher, TimeSpan testScanDelay = default, string? testScanGate = null)
    {
        _testScanGate = testScanGate;
        _frameEdge = new FrameEdge(this);
        Name = "mainForm"; // UIA AutomationId: lets tests find this form by identity.
        Text = Strings.AppTitle;
        ClientSize = new Size(640, 480);
        StartPosition = FormStartPosition.CenterScreen;
        _store = store;
        _launcher = launcher;
        _testScanDelay = testScanDelay;

        var layout = new TableLayoutPanel
        {
            Name = "layout",
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(8),
            TabIndex = 0,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_filterLabel, 0, 0);
        layout.Controls.Add(_filterBox, 1, 0);
        layout.Controls.Add(_gamesList, 0, 1);
        layout.SetColumnSpan(_gamesList, 2);

        _statusStrip.Items.Add(_statusLabel);
        _statusStrip.TabIndex = 1;

        MenuStrip menu = BuildMenu();

        // The fill control goes first so the docked menu bar and status strip keep their space.
        Controls.Add(layout);
        Controls.Add(_statusStrip);
        Controls.Add(menu);
        MainMenuStrip = menu;

        // NVDA+End: the status strip covers the window's bottom-left pixel (see FrameEdge), and its
        // name carries its text, because UI Automation shows the strip without children.
        _frameEdge.CoverEdgesWith(menu);
        _frameEdge.CoverEdgesWith(layout);
        _frameEdge.CoverEdgesWith(_statusStrip);
        _statusLabel.TextChanged += (_, _) => _statusStrip.AccessibleName = _statusLabel.Text;

        _announcer = new Announcer(this, _statusLabel, useNotifications: true);

        LoadResult<Library> library = store.LoadLibrary();
        LoadResult<Settings> settings = store.LoadSettings();
        _library = library.Value;
        _settings = settings.Value;
        _loadProblem = CombineMessages(library.Problem, settings.Problem);

        // A first run is a library that loaded cleanly with no games folder yet. After a load
        // problem the user hears the problem instead, and can choose the folder from the Library menu.
        _firstRun = library.Problem is null && string.IsNullOrEmpty(_library.GamesRoot);

        _filterBox.TextChanged += (_, _) => OnFilterChanged();
        _filterBox.KeyDown += OnFilterKeyDown;
        _gamesList.KeyDown += OnListKeyDown;
        _gamesList.KeyUp += OnListKeyUp;
        var shiftF10 = new ShiftF10Filter(this);
        Application.AddMessageFilter(shiftF10);
        Shown += OnShown;
        FormClosed += (_, _) =>
        {
            Application.RemoveMessageFilter(shiftF10);
            StopStartupTimer();
            _scanCts?.Cancel();
        };
        _gamesList.SelectedIndexChanged += (_, _) =>
        {
            if (_gamesList.SelectedItem is GameRow { Game: { } game })
            {
                _lastSelectedGameId = game.Id;
            }
        };

        int shown = RefillList();
        _announcer.Status(CountMessage(shown));
    }

    private void OnShown(object? sender, EventArgs e)
    {
        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"mainForm shown; {TestKeyLog.KeyState()}");
        }

        ActiveControl = _gamesList;
        if (_firstRun)
        {
            // Queued, so the window is shown and read before the message box opens over it.
            BeginInvoke(RunFirstRun);
        }
        else if (_settings.ScanOnOpen && !string.IsNullOrEmpty(_library.GamesRoot))
        {
            _startupScanRunning = true;
            _announcer.Status(Strings.Scanning);
            StartScan(atStartup: true);
        }

        if (_loadProblem is not null || _startupScanRunning)
        {
            StartStartupTimer();
        }
    }

    /// <summary>
    /// Starts the one-shot timer for the startup announcement. A deliberate moment after the window
    /// is shown: the screen reader first speaks the window, the list and its selected row, which an
    /// immediate message would cut off. (It also gives UI Automation clients that attach to the new
    /// window time to listen.)
    /// </summary>
    private void StartStartupTimer()
    {
        StopStartupTimer();
        _startupTimer = new System.Windows.Forms.Timer { Interval = StartupAnnouncementDelayMs };
        _startupTimer.Tick += (_, _) =>
        {
            StopStartupTimer();
            _startupDelayOver = true;
            TryAnnounceStartup();
        };
        _startupTimer.Start();
    }

    /// <summary>Stops and releases the startup timer, if any (also when the window closes first).</summary>
    private void StopStartupTimer()
    {
        _startupTimer?.Stop();
        _startupTimer?.Dispose();
        _startupTimer = null;
    }

    /// <summary>
    /// Makes the startup announcement once both the delay has passed and the scan on open (if any)
    /// has finished: the load problem and the scan result as one message, since NVDA speaks only
    /// the latest of several quick notifications. Called by the timer and by the scan's end, so
    /// exactly one of them gets here with both conditions met.
    /// </summary>
    private void TryAnnounceStartup()
    {
        if (!_startupDelayOver || _startupScanRunning)
        {
            return;
        }

        string? message = CombineMessages(_loadProblem, _startupScanMessage);
        if (message is null)
        {
            return;
        }

        if (_loadProblem is not null || _startupScanIsError)
        {
            _announcer.Error(message);
        }
        else
        {
            _announcer.Info(message);
        }
    }

    private void RunFirstRun()
    {
        MessageBox.Show(this, Strings.FirstRunIntro, Strings.FirstRunTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
        ChooseGamesFolder();
    }

    private static string Format(string format, string name) => string.Format(CultureInfo.CurrentCulture, format, name);

    private static string? CombineMessages(params string?[] messages)
    {
        string[] present = messages.Where(m => !string.IsNullOrEmpty(m)).Select(m => m!).ToArray();
        return present.Length == 0 ? null : string.Join(" ", present);
    }
}
