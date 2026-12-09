using System.Globalization;
using System.Security.AccessControl;
using System.Security.Principal;
using GamesLauncher.Core.Scanning;
using GamesLauncher.Core.Tests.Fixtures;

namespace GamesLauncher.Core.Tests.Scanning;

[TestClass]
public class FolderScannerTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    [TestMethod]
    public void Scan_FindsExpectedGames()
    {
        using var tree = RealFolderFixtures.Build();
        var result = FolderScanner.Scan(tree.Root, English);

        string[] expected =
        [
            "AGNow", "beat", "FreightFate", "JMaster Duel Bot", "librw gl3 glfw oal",
            "Persona 4 Golden Access", "PuertoBravo", "Super Liam", "wickets",
        ];
        CollectionAssert.AreEquivalent(expected, result.Games.Select(g => g.Name.DisplayName).ToArray());
    }

    [TestMethod]
    public void Scan_SkipsFoldersWithoutPrograms()
    {
        using var tree = RealFolderFixtures.Build();
        var result = FolderScanner.Scan(tree.Root, English);

        CollectionAssert.AreEqual(
            new[] { "BlindDuel-1.0", "course-of-temptation-desktop" },
            result.Skipped.Select(s => s.FolderName).ToArray());
        Assert.IsTrue(result.Skipped.All(s => s.Reason == FolderScanner.ReasonNoProgram));
    }

    [TestMethod]
    public void Scan_SuperLiam_UsesInnerFolderName()
    {
        using var tree = RealFolderFixtures.Build();
        var game = FolderScanner.Scan(tree.Root, English).Games.Single(g => g.FolderName == "SuperLiam_windows");

        Assert.AreEqual("Super Liam", game.Name.DisplayName);
        CollectionAssert.AreEqual(new[] { "Super Liam\\Super Liam.exe" }, game.Exes.Ranked.Select(c => c.RelativePath).ToArray());
    }

    [TestMethod]
    public void Scan_Persona_UsesInnerNameAndOuterVersion()
    {
        using var tree = RealFolderFixtures.Build();
        var game = FolderScanner.Scan(tree.Root, English).Games.Single(g => g.FolderName.StartsWith("Persona", StringComparison.Ordinal));

        Assert.AreEqual("Persona 4 Golden Access", game.Name.DisplayName);
        Assert.AreEqual("2.0.0", game.Name.Version);
    }

    [TestMethod]
    public void Scan_FreightFate_VersionFromOuterFolder()
    {
        using var tree = RealFolderFixtures.Build();
        var game = FolderScanner.Scan(tree.Root, English).Games.Single(g => g.Name.DisplayName == "FreightFate");

        Assert.AreEqual("1.9.7", game.Name.Version);
    }

    [TestMethod]
    public void Scan_DocumentsAreDetected()
    {
        using var tree = RealFolderFixtures.Build();
        var game = FolderScanner.Scan(tree.Root, English).Games.Single(g => g.Name.DisplayName == "wickets");

        CollectionAssert.AreEqual(new[] { "README.md" }, game.Documents.ToArray());
    }

    [TestMethod]
    public void Scan_UnreadableFolder_IsSkippedWithReason()
    {
        using var tree = RealFolderFixtures.Build();
        tree.AddFile("Locked/locked.exe");
        string locked = Path.Combine(tree.Root, "Locked");
        var user = WindowsIdentity.GetCurrent().User!;
        var rule = new FileSystemAccessRule(user, FileSystemRights.ListDirectory, AccessControlType.Deny);

        var security = new DirectoryInfo(locked).GetAccessControl();
        security.AddAccessRule(rule);
        new DirectoryInfo(locked).SetAccessControl(security);
        try
        {
            var result = FolderScanner.Scan(tree.Root, English);

            var skipped = result.Skipped.Single(s => s.FolderName == "Locked");
            Assert.AreEqual(FolderScanner.ReasonUnreadable, skipped.Reason);
            Assert.AreEqual(9, result.Games.Count);
        }
        finally
        {
            security = new DirectoryInfo(locked).GetAccessControl();
            security.RemoveAccessRule(rule);
            new DirectoryInfo(locked).SetAccessControl(security);
        }
    }

    [TestMethod]
    public void Scan_Cancelled_Throws()
    {
        using var tree = RealFolderFixtures.Build();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => FolderScanner.Scan(tree.Root, English, cts.Token));
    }
}
