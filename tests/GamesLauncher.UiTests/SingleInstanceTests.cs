using System.Diagnostics;
using GamesLauncher.Core.Model;

namespace GamesLauncher.UiTests;

/// <summary>
/// One launcher per data folder: a second copy for the same folder asks the first to come to the
/// front and exits without touching library.json; copies with different data folders (as every UI
/// test has its own) run side by side. Run only through tools/HiddenDesktopRunner.
/// </summary>
[TestClass]
public sealed class SingleInstanceTests
{
    /// <summary>Generous: a .NET WinForms start, the mutex check and the request to the first copy.</summary>
    private static readonly TimeSpan SecondCopyExitWait = TimeSpan.FromSeconds(20);

    private AppSession? _session;
    private AppSession? _other;

    [TestCleanup]
    public void Cleanup()
    {
        try
        {
            _other?.Dispose();
        }
        finally
        {
            _session?.Dispose();
        }
    }

    [TestMethod]
    public void SecondCopy_SameDataFolder_ExitsAndLeavesTheLibraryAlone()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")]);
        string library = Path.Combine(_session.DataFolder, "library.json");
        string before = File.ReadAllText(library);

        var start = new ProcessStartInfo(BuiltExe.Find(Path.Combine("src", "GamesLauncher.App"), "GamesLauncher.App.exe"))
        {
            UseShellExecute = false,
        };
        start.Environment[DataPaths.EnvironmentVariable] = _session.DataFolder;
        using Process second = Process.Start(start) ?? throw new AssertFailedException("The second copy did not start.");
        try
        {
            Assert.IsTrue(
                second.WaitForExit(SecondCopyExitWait),
                "A second launcher for the same data folder should hand over to the first and exit. If it is still " +
                $"running, it is probably showing 'already running' because it could not reach the first. Other windows: {_session.DescribeOtherAppWindows()}");
            Assert.AreEqual(0, second.ExitCode, "The second copy should exit normally.");
        }
        finally
        {
            if (!second.HasExited)
            {
                second.Kill();
            }
        }

        Assert.AreEqual(before, File.ReadAllText(library), "The second copy must not write library.json.");
        CollectionAssert.AreEqual(new[] { "Alpha Strike" }, _session.RowNames(), "The first launcher keeps running with its list.");
    }

    [TestMethod]
    public void TwoCopies_DifferentDataFolders_RunSideBySide()
    {
        _session = AppSession.Start([AppSession.MakeGame("Alpha Strike")]);
        _other = AppSession.Start([AppSession.MakeGame("Beta Racer")]);

        CollectionAssert.AreEqual(new[] { "Alpha Strike" }, _session.RowNames(), "First launcher's list");
        CollectionAssert.AreEqual(new[] { "Beta Racer" }, _other.RowNames(), "Second launcher's list (its own data folder)");
    }
}
