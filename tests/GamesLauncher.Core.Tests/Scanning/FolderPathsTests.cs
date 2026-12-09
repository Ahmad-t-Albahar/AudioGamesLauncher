using System.Runtime.InteropServices;
using System.Text;
using GamesLauncher.Core.Scanning;
using GamesLauncher.Core.Tests.Fixtures;

namespace GamesLauncher.Core.Tests.Scanning;

[TestClass]
public partial class FolderPathsTests
{
    [TestMethod]
    public void Canonical_ShortNameOfExistingFolder_GivesLongName()
    {
        using var tree = FixtureTree.Create("A Rather Long Folder Name/game.exe");
        string longPath = Path.Combine(tree.Root, "A Rather Long Folder Name");
        string shortPath = ShortPath(longPath);
        if (string.Equals(shortPath, longPath, StringComparison.OrdinalIgnoreCase))
        {
            Assert.Inconclusive("This volume makes no short (8.3) names, so there is nothing to expand.");
        }

        Assert.AreEqual(Expected(longPath), FolderPaths.Canonical(shortPath), ignoreCase: true);
        Assert.AreEqual(Expected(longPath), FolderPaths.Canonical(longPath + Path.DirectorySeparatorChar), ignoreCase: true);
    }

    [TestMethod]
    public void Canonical_MissingPath_IsTheFullPathWithoutTrailingSeparator()
    {
        Assert.AreEqual(@"C:\Nowhere\At All", FolderPaths.Canonical(@"C:\Nowhere\At All\"));
        Assert.AreEqual(@"C:\Nowhere\At All", FolderPaths.Canonical(@"C:/Nowhere/At All"));
        Assert.AreEqual(@"D:\", FolderPaths.Canonical(@"D:\"));
    }

    [TestMethod]
    public void IsSameOrInside_ComparesWithoutCaseOrTrailingSeparator()
    {
        Assert.IsTrue(FolderPaths.IsSameOrInside(@"C:\Games\Alpha", @"c:\games\ALPHA\"));
        Assert.IsTrue(FolderPaths.IsSameOrInside(@"C:\Games\Alpha\bin\a.exe", @"C:\Games\Alpha"));
        Assert.IsTrue(FolderPaths.IsSameOrInside(@"D:\Game\a.exe", @"D:\"));
        Assert.IsFalse(FolderPaths.IsSameOrInside(@"C:\Games\Alpha 2", @"C:\Games\Alpha"));
        Assert.IsFalse(FolderPaths.IsSameOrInside(@"C:\Games", @"C:\Games\Alpha"));
    }

    [TestMethod]
    public void IsSameOrInside_ShortAndLongNamesOfTheSameFolder_Match()
    {
        using var tree = FixtureTree.Create("A Rather Long Folder Name/game.exe");
        string longPath = Path.Combine(tree.Root, "A Rather Long Folder Name");
        string shortPath = ShortPath(longPath);
        if (string.Equals(shortPath, longPath, StringComparison.OrdinalIgnoreCase))
        {
            Assert.Inconclusive("This volume makes no short (8.3) names, so there is nothing to compare.");
        }

        Assert.IsTrue(FolderPaths.IsSameOrInside(Path.Combine(longPath, "game.exe"), shortPath));
        Assert.IsTrue(FolderPaths.IsSameOrInside(Path.Combine(shortPath, "game.exe"), longPath));
    }

    [TestMethod]
    public void Canonical_ThroughJunction_GivesTheTargetFolder()
    {
        using var tree = FixtureTree.Create("Real Games/Alpha/alpha.exe");
        string target = Path.Combine(tree.Root, "Real Games");
        string link = Path.Combine(tree.Root, "Linked Games");
        if (!TryMakeJunction(link, target))
        {
            Assert.Inconclusive("A directory junction could not be made here (mklink /J failed).");
        }

        try
        {
            Assert.AreEqual(
                FolderPaths.Canonical(Path.Combine(target, "Alpha")),
                FolderPaths.Canonical(Path.Combine(link, "Alpha")),
                ignoreCase: true,
                "A folder reached through a junction is the folder the junction points to.");
            Assert.IsTrue(FolderPaths.IsSameOrInside(Path.Combine(link, "Alpha", "alpha.exe"), target));
        }
        finally
        {
            Directory.Delete(link); // Removes only the junction, never the target's files.
        }
    }

    /// <summary>Makes a directory junction with cmd's mklink /J (no window; no admin rights needed).</summary>
    private static bool TryMakeJunction(string link, string target)
    {
        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("mklink");
        start.ArgumentList.Add("/J");
        start.ArgumentList.Add(link);
        start.ArgumentList.Add(target);
        try
        {
            using var process = System.Diagnostics.Process.Start(start);
            if (process is null)
            {
                return false;
            }

            process.StandardOutput.ReadToEnd();
            process.StandardError.ReadToEnd();
            return process.WaitForExit(10_000) && process.ExitCode == 0 && Directory.Exists(link);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>The long form of the whole path, as Windows gives it (the temp folder itself may be short).</summary>
    private static string Expected(string path)
    {
        var buffer = new StringBuilder(1024);
        uint length = GetLongPathNameW(path, buffer, (uint)buffer.Capacity);
        Assert.AreNotEqual(0u, length, "GetLongPathName failed in the test itself.");
        return buffer.ToString();
    }

    private static string ShortPath(string path)
    {
        var buffer = new StringBuilder(1024);
        uint length = GetShortPathNameW(path, buffer, (uint)buffer.Capacity);
        Assert.AreNotEqual(0u, length, "GetShortPathName failed in the test itself.");
        return buffer.ToString();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetShortPathNameW(string longPath, StringBuilder shortPath, uint bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathNameW(string shortPath, StringBuilder longPath, uint bufferLength);
}
