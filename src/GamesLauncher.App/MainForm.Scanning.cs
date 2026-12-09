using System.Globalization;
using GamesLauncher.App.Dialogs;
using GamesLauncher.Core.Detection;
using GamesLauncher.Core.Filtering;
using GamesLauncher.Core.Launching;
using GamesLauncher.Core.Model;
using GamesLauncher.Core.Scanning;

namespace GamesLauncher.App;

internal sealed partial class MainForm
{
    /// <summary>Library > Choose games folder: asks for the folder, records it and scans it.</summary>
    private void ChooseGamesFolder()
    {
        if (_scanCts is not null)
        {
            _announcer.Info(Strings.AlreadyScanning);
            return;
        }

        string? chosen;
        using (var dialog = new FolderBrowserDialog
        {
            Description = Strings.ChooseFolderDescription,
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
        })
        {
            if (!string.IsNullOrEmpty(_library.GamesRoot))
            {
                dialog.InitialDirectory = _library.GamesRoot;
            }

            chosen = dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dialog.SelectedPath)
                ? dialog.SelectedPath
                : null;
        }

        FocusSelectedGame();
        if (chosen is null)
        {
            if (string.IsNullOrEmpty(_library.GamesRoot))
            {
                _announcer.Info(Strings.NoFolderChosen);
            }

            return;
        }

        // The new folder is recorded (and saved) only when its scan succeeds (FinishScan), so a save
        // during the scan, or a failed scan, keeps the old folder and "the list was not changed" stays true.
        var rootChange = new RootChange(chosen);
        _announcer.Info(Strings.Scanning);
        StartScan(atStartup: false, rootChange);
    }

    /// <summary>Library > Rescan (F5).</summary>
    private void RequestRescan()
    {
        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"RequestRescan: scan running={_scanCts is not null}, games folder set={!string.IsNullOrEmpty(_library.GamesRoot)}");
        }

        if (_scanCts is not null)
        {
            _announcer.Info(Strings.AlreadyScanning);
            return;
        }

        if (string.IsNullOrEmpty(_library.GamesRoot))
        {
            _announcer.Info(Strings.NoGamesFolder);
            return;
        }

        _announcer.Info(Strings.Scanning);
        StartScan(atStartup: false);
    }

    /// <summary>
    /// Scans the games folder on a thread-pool thread, then applies the result on the UI thread
    /// through <see cref="Control.InvokeAsync(Action, CancellationToken)"/>. Nothing here moves focus,
    /// and the UI thread stays free, so typing in the filter keeps working during the scan.
    /// Closing the window cancels the scan.
    /// </summary>
    /// <param name="rootChange">
    /// Set when the user just chose a new games folder: that folder is scanned, and it becomes the
    /// library's games folder only when the scan succeeds.
    /// </param>
    /// <param name="afterScan">
    /// Run (queued) after a successful scan instead of speaking its summary, which then goes to the
    /// status bar only: the command that asked for the scan opens its dialog next, and the dialog's
    /// own speech would cut the summary off anyway.
    /// </param>
    private async void StartScan(bool atStartup, RootChange? rootChange = null, Action? afterScan = null)
    {
        string root = rootChange?.NewRoot ?? _library.GamesRoot!;
        CultureInfo culture = CultureInfo.CurrentUICulture;
        TimeSpan delay = _testScanDelay;
        string? gate = _testScanGate;
        var cts = new CancellationTokenSource();
        _scanCts = cts;

        ScanOutcome outcome = await Task.Run(() => ScanInBackground(root, culture, delay, gate, cts.Token)).ConfigureAwait(false);
        try
        {
            await InvokeAsync(() => FinishScan(cts, outcome, atStartup, rootChange, afterScan), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
        {
            // The window closed while scanning: there is nothing left to update.
        }
    }

    /// <summary>
    /// Runs on a thread-pool thread; returns every outcome instead of throwing, so the
    /// <c>async void</c> caller can never end the app. Only fatal runtime errors escape.
    /// </summary>
    private static async Task<ScanOutcome> ScanInBackground(
        string root, CultureInfo culture, TimeSpan testDelay, string? testGate, CancellationToken ct)
    {
        try
        {
            ScanResult result = FolderScanner.Scan(root, culture, ct);
            if (testDelay > TimeSpan.Zero)
            {
                await Task.Delay(testDelay, ct).ConfigureAwait(false);
            }

            if (testGate is not null)
            {
                await WaitForTestGate(testGate, ct).ConfigureAwait(false);
            }

            return new ScanOutcome(result, null, Cancelled: false);
        }
        catch (OperationCanceledException)
        {
            return new ScanOutcome(null, null, Cancelled: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or System.Security.SecurityException)
        {
            // Scan throws when the games folder itself is missing or unreadable.
            return Unreadable(root);
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or AccessViolationException
            or System.Runtime.InteropServices.SEHException))
        {
            // Anything unexpected from the scan gets the same plain message rather than ending the app.
            return Unreadable(root);
        }
    }

    /// <summary>
    /// Test-only (GAMESLAUNCHER_TEST_SCAN_GATE): holds the scan until the gate file exists, so a UI
    /// test, not a clock, decides when the scan ends. Ends early when the scan is cancelled (also when
    /// the window closes); after <see cref="TestScanGateLimit"/> the scan goes on and the key log says so.
    /// </summary>
    private static async Task WaitForTestGate(string gate, CancellationToken ct)
    {
        TestKeyLog.Write($"scan gate: waiting for {gate}");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!File.Exists(gate))
        {
            if (clock.Elapsed >= TestScanGateLimit)
            {
                TestKeyLog.Write($"scan gate: TIMED OUT after {TestScanGateLimit.TotalSeconds} s without {gate}; the scan ends anyway");
                return;
            }

            await Task.Delay(50, ct).ConfigureAwait(false);
        }

        TestKeyLog.Write($"scan gate: released after {clock.ElapsedMilliseconds} ms");
    }

    private static ScanOutcome Unreadable(string root) =>
        new(null, string.Format(CultureInfo.CurrentCulture, Strings.GamesFolderUnreadable, root), Cancelled: false);

    /// <summary>UI thread: merges the scan into the library, refreshes the list in place, saves and announces.</summary>
    private void FinishScan(
        CancellationTokenSource cts, ScanOutcome outcome, bool atStartup, RootChange? rootChange, Action? afterScan)
    {
        if (_scanCts == cts)
        {
            _scanCts = null;
        }

        cts.Dispose();
        if (outcome.Cancelled || IsDisposed)
        {
            return;
        }

        string message;
        bool isError;
        if (outcome.Result is { } result)
        {
            if (rootChange is not null)
            {
                // Only now, after the new folder was read, does it replace the old one.
                _library.GamesRoot = rootChange.NewRoot;
            }

            MergeSummary summary = LibraryMerger.Merge(_library, result, Directory.Exists);
            _lastSkipped = result.Skipped;
            _libraryChanged = true;
            RefillList();
            message = string.Format(
                CultureInfo.CurrentCulture, Strings.ScanSummary,
                summary.Total, summary.NeedConfirming, summary.Missing, summary.Skipped);
            isError = false;
        }
        else
        {
            message = outcome.Error!; // Not cancelled and no result: ScanInBackground always sets the error.
            isError = true;
        }

        if (_libraryChanged && !TrySaveLibrary())
        {
            message = $"{message} {Strings.LibraryNotSaved}";
            isError = true;
        }

        if (atStartup)
        {
            _startupScanRunning = false;
            _startupScanMessage = message;
            _startupScanIsError = isError;
            TryAnnounceStartup();
        }
        else if (isError)
        {
            _announcer.Error(message);
        }
        else if (afterScan is not null)
        {
            _announcer.Status(message);
        }
        else
        {
            _announcer.Info(message);
        }

        // Only after a scan that worked and was saved: an error was just spoken, and a dialog opening
        // now would cut it off.
        if (afterScan is not null && !isError)
        {
            BeginInvoke(afterScan);
        }
    }

    /// <summary>Saves the library; false (and the changes stay pending) when the store refuses or writing fails.</summary>
    private bool TrySaveLibrary()
    {
        try
        {
            _store.SaveLibrary(_library);
            _libraryChanged = false;
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A games folder change waiting on its scan: the chosen folder, recorded only if its scan succeeds.</summary>
    private sealed record RootChange(string NewRoot);

    /// <summary>What a background scan produced: a result, a plain error message, or cancellation.</summary>
    private sealed record ScanOutcome(ScanResult? Result, string? Error, bool Cancelled);
}
