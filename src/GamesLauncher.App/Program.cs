using System.Globalization;
using GamesLauncher.Core.Launching;
using GamesLauncher.Core.Model;

namespace GamesLauncher.App;

internal static class Program
{
    /// <summary>
    /// Test-only: milliseconds every scan waits after reading the folder, so UI tests can act while
    /// a scan is running. Unset (the normal case) means no wait.
    /// </summary>
    public const string TestScanDelayVariable = "GAMESLAUNCHER_TEST_SCAN_DELAY_MS";

    /// <summary>
    /// Test-only: a file path. While set, every scan, after reading the folder, waits until that file
    /// exists (at most <see cref="MainForm.TestScanGateLimit"/>), so a UI test decides exactly when a
    /// scan ends. Unset (the normal case) means no wait.
    /// </summary>
    public const string TestScanGateVariable = "GAMESLAUNCHER_TEST_SCAN_GATE";

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        string dataFolder = DataPaths.Locate();
        try
        {
            Directory.CreateDirectory(dataFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or System.Security.SecurityException)
        {
            MessageBox.Show(
                string.Format(CultureInfo.CurrentCulture, Strings.DataFolderUnusable, dataFolder),
                Strings.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        // One launcher per data folder, so two copies never overwrite each other's library.json.
        using SingleInstance? guard = SingleInstance.TryAcquire(dataFolder);
        if (guard is null)
        {
            if (!SingleInstance.BringExistingToFront())
            {
                MessageBox.Show(Strings.AlreadyRunning, Strings.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            return;
        }

        TestKeyLog.Install(); // Test-only; does nothing unless the UI tests set its variable.
        // Test-only: with GAMESLAUNCHER_TEST_STARTER_LOG set, nothing is started; each start is logged.
        var launcher = new GameLauncher(TestProcessStarter.Choose(), TimeProvider.System);
        string? gate = Environment.GetEnvironmentVariable(TestScanGateVariable);
        Application.Run(new MainForm(
            new LibraryStore(dataFolder), launcher, TestScanDelay(), string.IsNullOrEmpty(gate) ? null : gate));
    }

    private static TimeSpan TestScanDelay() =>
        int.TryParse(
            Environment.GetEnvironmentVariable(TestScanDelayVariable),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int milliseconds)
            ? TimeSpan.FromMilliseconds(milliseconds)
            : TimeSpan.Zero;
}
