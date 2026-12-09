using System.Globalization;
using GamesLauncher.Core.Model;
using GamesLauncher.Core.Scanning;
using GamesLauncher.Core.Tests.Fixtures;

namespace GamesLauncher.Core.Tests.Scanning;

[TestClass]
public class LibraryMergerTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    private static MergeSummary ScanAndMerge(Library library, FixtureTree tree) =>
        LibraryMerger.Merge(library, FolderScanner.Scan(tree.Root, English), Directory.Exists);

    private static Game GameNamed(Library library, string displayName) =>
        library.Games.Single(g => g.DisplayName == displayName);

    [TestMethod]
    public void Merge_EmptyLibrary_AddsAllAndCounts()
    {
        using var tree = RealFolderFixtures.Build();
        var library = new Library { GamesRoot = tree.Root };

        var summary = ScanAndMerge(library, tree);

        Assert.AreEqual(new MergeSummary(Total: 9, Added: 9, NeedConfirming: 2, Missing: 0, NewVersions: 0, Skipped: 2), summary);
        Assert.AreEqual(9, library.Games.Select(g => g.Id).Distinct().Count());
        Assert.IsTrue(library.Games.All(g => g.Id != Guid.Empty && !g.Confirmed && !g.AddedByHand));

        var agnow = GameNamed(library, "AGNow");
        Assert.AreEqual("AGNow-2.3.21", agnow.FolderPath);
        Assert.AreEqual("agnow", agnow.NameKey);
        Assert.AreEqual("2.3.21", agnow.DetectedVersion);
        Assert.AreEqual(new LaunchEntry("AGNow", "AGNow\\agnow.exe"), agnow.Entries.Single());
        Assert.AreEqual("AGNow\\readme.txt", agnow.ReadmeRelativePath);
        Assert.AreEqual(GameStatus.Ok, agnow.Status);

        var puerto = GameNamed(library, "PuertoBravo");
        Assert.AreEqual(GameStatus.NeedsConfirmation, puerto.Status);
        Assert.AreEqual(4, puerto.CandidateExes.Count);
        Assert.AreEqual("PuertoBravo.exe", puerto.Entries.Single().ExeRelativePath);
        Assert.AreEqual(GameStatus.NeedsConfirmation, GameNamed(library, "librw gl3 glfw oal").Status);
    }

    [TestMethod]
    public void Merge_Rescan_KeepsConfirmedChoicesAndNotes()
    {
        using var tree = RealFolderFixtures.Build();
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);

        var puerto = GameNamed(library, "PuertoBravo");
        var id = puerto.Id;
        puerto.DisplayName = "Puerto Bravo";
        puerto.Entries = [new LaunchEntry("Server", "PuertoBravoServidor.exe"), new LaunchEntry("Editor", "EditorMods.exe", "-x")];
        puerto.ReadmeRelativePath = "LEEME.txt";
        puerto.Notes = "my notes";
        puerto.Website = "https://example.org";
        puerto.Confirmed = true;

        var re3 = GameNamed(library, "librw gl3 glfw oal");
        re3.Entries = [new LaunchEntry("re3", "gone.exe")];
        re3.ReadmeRelativePath = "gone.txt";

        var summary = ScanAndMerge(library, tree);

        Assert.AreEqual(new MergeSummary(Total: 9, Added: 0, NeedConfirming: 1, Missing: 0, NewVersions: 0, Skipped: 2), summary);
        puerto = library.Games.Single(g => g.Id == id);
        Assert.AreEqual("Puerto Bravo", puerto.DisplayName);
        CollectionAssert.AreEqual(
            new[] { new LaunchEntry("Server", "PuertoBravoServidor.exe"), new LaunchEntry("Editor", "EditorMods.exe", "-x") },
            puerto.Entries);
        Assert.AreEqual("LEEME.txt", puerto.ReadmeRelativePath);
        CollectionAssert.DoesNotContain(puerto.OtherDocuments, "LEEME.txt");
        Assert.AreEqual("my notes", puerto.Notes);
        Assert.AreEqual("https://example.org", puerto.Website);
        Assert.IsTrue(puerto.Confirmed);
        Assert.AreEqual(GameStatus.Ok, puerto.Status);
        Assert.AreEqual(4, puerto.CandidateExes.Count);

        // Unconfirmed games are reset from detection.
        Assert.AreNotEqual("gone.exe", re3.Entries[0].ExeRelativePath);
        CollectionAssert.Contains(re3.CandidateExes, re3.Entries[0].ExeRelativePath);
        Assert.IsNull(re3.ReadmeRelativePath);
    }

    [TestMethod]
    public void Merge_ConfirmedGameWithNoEntries_NeedsConfirmingAgain()
    {
        using var tree = RealFolderFixtures.Build();
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);
        var puerto = GameNamed(library, "PuertoBravo");
        puerto.Confirmed = true;
        puerto.Entries = [];

        ScanAndMerge(library, tree);

        Assert.IsFalse(puerto.Confirmed);
        Assert.AreEqual(GameStatus.NeedsConfirmation, puerto.Status);
        Assert.AreEqual("PuertoBravo.exe", puerto.Entries.Single().ExeRelativePath);
    }

    [TestMethod]
    public void Merge_RelativeFolderWithoutRoot_IsMissingAndNeverCheckedRelative()
    {
        using var tree = FixtureTree.Create("Other/readme.txt");
        var library = new Library
        {
            GamesRoot = null,
            Games =
            [
                new Game
                {
                    Id = Guid.NewGuid(), DisplayName = "Foo", NameKey = "foo", FolderPath = "Foo",
                    Entries = [new LaunchEntry("Foo", "foo.exe")], CandidateExes = ["foo.exe"],
                    Confirmed = true, Status = GameStatus.Ok,
                    OlderVersions = [new OlderVersion("Foo 0.9", "0.9")],
                },
            ],
        };
        var checkedPaths = new List<string>();

        // A folder check that says yes to everything: only the resolving can make the game missing.
        var summary = LibraryMerger.Merge(library, FolderScanner.Scan(tree.Root, English), path =>
        {
            checkedPaths.Add(path);
            return true;
        });

        Assert.AreEqual(GameStatus.Missing, library.Games.Single().Status);
        Assert.AreEqual(1, summary.Missing);
        Assert.IsEmpty(library.Games.Single().OlderVersions, "An older version with a relative folder and no root is gone too.");
        Assert.IsTrue(checkedPaths.All(Path.IsPathRooted), $"Only rooted paths may be checked; checked: {string.Join(" | ", checkedPaths)}");
    }

    [TestMethod]
    public void Merge_FolderGone_MarksMissingAndKeepsGame()
    {
        using var tree = RealFolderFixtures.Build();
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);
        GameNamed(library, "wickets").Notes = "keep me";

        Directory.Delete(Path.Combine(tree.Root, "wickets-1.3.0-windows-x64"), recursive: true);
        var summary = ScanAndMerge(library, tree);

        Assert.AreEqual(new MergeSummary(Total: 9, Added: 0, NeedConfirming: 2, Missing: 1, NewVersions: 0, Skipped: 2), summary);
        var wickets = GameNamed(library, "wickets");
        Assert.AreEqual(GameStatus.Missing, wickets.Status);
        Assert.AreEqual("keep me", wickets.Notes);
        Assert.AreEqual("wickets-1.3.0-windows-x64", wickets.FolderPath);
    }

    [TestMethod]
    public void Merge_FolderBack_ClearsMissing()
    {
        using var tree = RealFolderFixtures.Build();
        var library = new Library { GamesRoot = tree.Root };
        var scan = FolderScanner.Scan(tree.Root, English);
        LibraryMerger.Merge(library, scan, _ => false);
        Assert.IsTrue(library.Games.All(g => g.Status == GameStatus.Missing));
        GameNamed(library, "AGNow").Confirmed = true;

        var summary = LibraryMerger.Merge(library, scan, Directory.Exists);

        Assert.AreEqual(0, summary.Missing);
        Assert.AreEqual(GameStatus.Ok, GameNamed(library, "wickets").Status);
        Assert.AreEqual(GameStatus.Ok, GameNamed(library, "AGNow").Status);
        Assert.AreEqual(GameStatus.NeedsConfirmation, GameNamed(library, "PuertoBravo").Status);
    }

    [TestMethod]
    public void Merge_NewerVersionFolder_UpdatesSameGame()
    {
        using var tree = FixtureTree.Create("AGNow-2.3.21/AGNow/agnow.exe", "AGNow-2.3.21/AGNow/readme.txt");
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);
        var game = library.Games.Single();
        game.Confirmed = true;
        game.Notes = "my notes";
        game.Website = "https://example.org";
        game.Entries.Add(new LaunchEntry("Extra", "AGNow\\tool.exe"));

        tree.AddFile("AGNow-2.3.22/AGNow/agnow.exe");
        tree.AddFile("AGNow-2.3.22/AGNow/readme.txt");
        var summary = ScanAndMerge(library, tree);

        Assert.AreEqual(1, summary.NewVersions);
        Assert.AreEqual(0, summary.Added);
        game = library.Games.Single(g => g.NameKey == "agnow");
        Assert.AreEqual("AGNow-2.3.22", game.FolderPath);
        Assert.AreEqual("2.3.22", game.DetectedVersion);
        Assert.AreEqual("my notes", game.Notes);
        Assert.AreEqual("https://example.org", game.Website);
        Assert.IsTrue(game.Confirmed);
        Assert.AreEqual(GameStatus.Ok, game.Status);
        CollectionAssert.AreEqual(
            new[] { new LaunchEntry("AGNow", "AGNow\\agnow.exe"), new LaunchEntry("Extra", "AGNow\\tool.exe") },
            game.Entries);
        CollectionAssert.AreEqual(new[] { new OlderVersion("AGNow-2.3.21", "2.3.21") }, game.OlderVersions);
    }

    [TestMethod]
    public void Merge_OlderVersionFolderSeenLater_GoesToOlderVersions()
    {
        using var tree = FixtureTree.Create("AGNow-2.3.22/AGNow/agnow.exe");
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);

        tree.AddFile("AGNow-2.3.21/AGNow/agnow.exe");
        var summary = ScanAndMerge(library, tree);
        var again = ScanAndMerge(library, tree);

        Assert.AreEqual(0, summary.NewVersions);
        Assert.AreEqual(0, summary.Added);
        Assert.AreEqual(1, again.Total);
        var game = library.Games.Single();
        Assert.AreEqual("AGNow-2.3.22", game.FolderPath);
        CollectionAssert.AreEqual(new[] { new OlderVersion("AGNow-2.3.21", "2.3.21") }, game.OlderVersions);
    }

    [TestMethod]
    public void Merge_OlderVersionFolderDeleted_IsDropped()
    {
        using var tree = FixtureTree.Create("AGNow-2.3.21/AGNow/agnow.exe", "AGNow-2.3.22/AGNow/agnow.exe");
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);
        Assert.AreEqual(1, library.Games.Single().OlderVersions.Count);

        Directory.Delete(Path.Combine(tree.Root, "AGNow-2.3.21"), recursive: true);
        ScanAndMerge(library, tree);

        Assert.AreEqual(0, library.Games.Single().OlderVersions.Count);
    }

    [TestMethod]
    public void Merge_DismissedOlderFolder_IsNotReAdded()
    {
        using var tree = FixtureTree.Create("AGNow-2.3.21/AGNow/agnow.exe", "AGNow-2.3.22/AGNow/agnow.exe");
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);
        var game = library.Games.Single();
        game.OlderVersions.Clear();
        game.DismissedFolders.Add("agnow-2.3.21");

        var summary = ScanAndMerge(library, tree);

        Assert.AreEqual(0, summary.Added);
        Assert.AreEqual(1, library.Games.Count);
        Assert.AreEqual("AGNow-2.3.22", game.FolderPath);
        Assert.AreEqual(0, game.OlderVersions.Count);
    }

    [TestMethod]
    public void Merge_DismissedNewerFolder_DoesNotSwitchForward()
    {
        using var tree = FixtureTree.Create("AGNow-2.3.21/AGNow/agnow.exe");
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);
        var game = library.Games.Single();
        game.DismissedFolders.Add("AGNow-2.3.22");

        tree.AddFile("AGNow-2.3.22/AGNow/agnow.exe");
        var summary = ScanAndMerge(library, tree);

        Assert.AreEqual(0, summary.NewVersions);
        Assert.AreEqual(0, summary.Added);
        Assert.AreEqual(1, library.Games.Count);
        Assert.AreEqual("AGNow-2.3.21", game.FolderPath);
        Assert.AreEqual(0, game.OlderVersions.Count);
    }

    [TestMethod]
    public void Merge_CurrentFolderGone_FallsBackToNewestOlderVersion()
    {
        using var tree = FixtureTree.Create(
            "AGNow-2.3.20/AGNow/agnow.exe", "AGNow-2.3.21/AGNow/agnow.exe", "AGNow-2.3.22/AGNow/agnow.exe");
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);
        var game = library.Games.Single();
        Assert.AreEqual("AGNow-2.3.22", game.FolderPath);
        game.Confirmed = true;
        game.Notes = "my notes";

        Directory.Delete(Path.Combine(tree.Root, "AGNow-2.3.22"), recursive: true);
        var summary = ScanAndMerge(library, tree);

        Assert.AreEqual(0, summary.Missing);
        Assert.AreEqual("AGNow-2.3.21", game.FolderPath);
        Assert.AreEqual("2.3.21", game.DetectedVersion);
        Assert.AreEqual(GameStatus.Ok, game.Status);
        Assert.IsTrue(game.Confirmed);
        Assert.AreEqual("my notes", game.Notes);
        Assert.AreEqual("AGNow\\agnow.exe", game.Entries.Single().ExeRelativePath);
        CollectionAssert.AreEqual(new[] { new OlderVersion("AGNow-2.3.20", "2.3.20") }, game.OlderVersions);
    }

    [TestMethod]
    public void Merge_NumericVersionCompare_TenIsNewerThanNine()
    {
        using var tree = FixtureTree.Create("AGNow-2.3.9/AGNow/agnow.exe");
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);

        tree.AddFile("AGNow-2.3.10/AGNow/agnow.exe");
        var summary = ScanAndMerge(library, tree);

        Assert.AreEqual(1, summary.NewVersions);
        var game = library.Games.Single();
        Assert.AreEqual("AGNow-2.3.10", game.FolderPath);
        CollectionAssert.AreEqual(new[] { new OlderVersion("AGNow-2.3.9", "2.3.9") }, game.OlderVersions);
    }

    [TestMethod]
    public void Merge_NoVersions_NewerLastWriteTimeWins()
    {
        using var tree = FixtureTree.Create("Some Game/game.exe");
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);

        tree.AddFile("Some.Game/game.exe");
        Directory.SetLastWriteTimeUtc(Path.Combine(tree.Root, "Some Game"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Directory.SetLastWriteTimeUtc(Path.Combine(tree.Root, "Some.Game"), new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var summary = ScanAndMerge(library, tree);

        Assert.AreEqual(1, summary.NewVersions);
        var game = library.Games.Single();
        Assert.AreEqual("Some.Game", game.FolderPath);
        CollectionAssert.AreEqual(new[] { new OlderVersion("Some Game", null) }, game.OlderVersions);
    }

    [TestMethod]
    public void Merge_NewVersionExeMoved_MatchesByFileName()
    {
        using var tree = FixtureTree.Create("AGNow-2.3.21/AGNow/agnow.exe");
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);
        library.Games[0].Confirmed = true;

        tree.AddFile("AGNow-2.3.22/AGNow/bin/agnow.exe");
        ScanAndMerge(library, tree);

        var game = library.Games.Single();
        Assert.AreEqual("AGNow-2.3.22", game.FolderPath);
        Assert.AreEqual("AGNow\\bin\\agnow.exe", game.Entries.Single().ExeRelativePath);
        Assert.IsTrue(game.Confirmed);
    }

    [TestMethod]
    public void Merge_NewVersionExeRenamed_NeedsConfirmingAgain()
    {
        using var tree = FixtureTree.Create("AGNow-2.3.21/AGNow/agnow.exe");
        var library = new Library { GamesRoot = tree.Root };
        ScanAndMerge(library, tree);
        library.Games[0].Confirmed = true;
        library.Games[0].Notes = "my notes";

        tree.AddFile("AGNow-2.3.22/AGNow/agnow_x64.exe");
        tree.AddFile("AGNow-2.3.22/AGNow/agnow_server.exe");
        var summary = ScanAndMerge(library, tree);

        Assert.AreEqual(1, summary.NeedConfirming);
        var game = library.Games.Single();
        Assert.AreEqual("AGNow-2.3.22", game.FolderPath);
        Assert.IsFalse(game.Confirmed);
        Assert.AreEqual(GameStatus.NeedsConfirmation, game.Status);
        Assert.AreEqual("my notes", game.Notes);
        CollectionAssert.Contains(game.CandidateExes, game.Entries.Single().ExeRelativePath);
    }

    [TestMethod]
    public void Merge_HandAddedOutsideRoot_NotMarkedMissingWhileFolderExists()
    {
        using var tree = FixtureTree.Create("AGNow-2.3.21/AGNow/agnow.exe");
        using var outside = FixtureTree.Create("agnow.exe");
        var handAdded = new Game
        {
            Id = Guid.NewGuid(),
            DisplayName = "AGNow",
            NameKey = "agnow",
            FolderPath = outside.Root,
            AddedByHand = true,
            Confirmed = true,
            Entries = [new LaunchEntry("AGNow", "agnow.exe")],
        };
        var library = new Library { GamesRoot = tree.Root, Games = [handAdded] };

        var summary = ScanAndMerge(library, tree);

        Assert.AreEqual(GameStatus.Ok, handAdded.Status);
        Assert.AreEqual(outside.Root, handAdded.FolderPath);
        Assert.AreEqual(0, summary.Missing);
        Assert.AreEqual(1, summary.Added);
        Assert.AreEqual(2, library.Games.Count);
    }

    private static Game HandAdded(string folderPath, string exe) => new()
    {
        Id = Guid.NewGuid(),
        DisplayName = "Hand",
        NameKey = "hand",
        FolderPath = folderPath,
        AddedByHand = true,
        Confirmed = true,
        Status = GameStatus.Ok,
        Entries = [new LaunchEntry("Hand", exe)],
        CandidateExes = [exe],
    };

    [TestMethod]
    public void Merge_HandAddedInSubfolderOfScannedFolder_NotAddedAgain()
    {
        using var tree = FixtureTree.Create("Foo/bin/foo.exe");
        var hand = HandAdded(@"Foo\bin", "foo.exe");
        var library = new Library { GamesRoot = tree.Root, Games = [hand] };

        var summary = ScanAndMerge(library, tree);

        Assert.AreSame(hand, library.Games.Single(), "The scanned folder holds the hand-added game, so it is not a new game.");
        Assert.AreEqual(0, summary.Added);
        Assert.AreEqual(GameStatus.Ok, hand.Status);
        Assert.AreEqual(@"Foo\bin", hand.FolderPath);
        CollectionAssert.AreEqual(new[] { new LaunchEntry("Hand", "foo.exe") }, hand.Entries);
    }

    [TestMethod]
    public void Merge_HandAddedFullPathInsideRoot_NotAddedAgain()
    {
        using var tree = FixtureTree.Create("Foo/foo.exe");
        var hand = HandAdded(Path.Combine(tree.Root, "Foo"), "foo.exe");
        var library = new Library { GamesRoot = tree.Root, Games = [hand] };

        var summary = ScanAndMerge(library, tree);

        Assert.AreSame(hand, library.Games.Single());
        Assert.AreEqual(0, summary.Added);
        Assert.AreEqual(GameStatus.Ok, hand.Status);
    }

    [TestMethod]
    public void Merge_HandAddedScannedFolder_RefreshedAndKept()
    {
        using var tree = FixtureTree.Create("Foo/foo.exe", "Foo/editor.exe");
        var hand = HandAdded("Foo", "editor.exe");
        var library = new Library { GamesRoot = tree.Root, Games = [hand] };

        var summary = ScanAndMerge(library, tree);

        Assert.AreSame(hand, library.Games.Single());
        Assert.AreEqual(0, summary.Added);
        Assert.IsTrue(hand.AddedByHand);
        Assert.IsTrue(hand.Confirmed);
        Assert.AreEqual(GameStatus.Ok, hand.Status);
        Assert.AreEqual("editor.exe", hand.Entries.Single().ExeRelativePath, "The user's program is kept.");
    }

    [TestMethod]
    public void Merge_HandAddedSkippedFolder_KeptAndNotCountedAsSkipped()
    {
        using var tree = FixtureTree.Create("Odd Game/lib/OddGame.exe", "Notes Only/readme.txt");
        var hand = HandAdded("Odd Game", @"lib\OddGame.exe");
        var library = new Library { GamesRoot = tree.Root, Games = [hand] };

        var scan = FolderScanner.Scan(tree.Root, English);
        var summary = LibraryMerger.Merge(library, scan, Directory.Exists);

        Assert.HasCount(2, scan.Skipped, "The scanner itself still skips both folders.");
        Assert.AreSame(hand, library.Games.Single());
        Assert.AreEqual(GameStatus.Ok, hand.Status);
        Assert.AreEqual(1, summary.Skipped, "A skipped folder that is a game in the list is not counted as skipped.");
    }

    [TestMethod]
    public void SkippedNotInLibrary_LeavesOutFoldersOfGamesAndFoldersHoldingThem()
    {
        var library = new Library
        {
            GamesRoot = @"C:\Games",
            Games =
            [
                HandAdded("Odd Game", "odd.exe"),
                HandAdded(@"Deep\a\b\c\d", "deep.exe"),
                HandAdded(@"C:\Games\Full Path", "full.exe"),
                HandAdded(@"D:\Elsewhere\Notes Only", "x.exe"),
            ],
        };
        SkippedFolder[] skipped =
        [
            new("Deep", FolderScanner.ReasonNoProgram),
            new("Full Path", FolderScanner.ReasonNoProgram),
            new("Notes Only", FolderScanner.ReasonNoProgram),
            new("Odd Game", FolderScanner.ReasonNoProgram),
            new("Odd Game 2", FolderScanner.ReasonUnreadable),
        ];

        var left = LibraryMerger.SkippedNotInLibrary(library, skipped);

        CollectionAssert.AreEqual(
            new[] { new SkippedFolder("Notes Only", FolderScanner.ReasonNoProgram), new SkippedFolder("Odd Game 2", FolderScanner.ReasonUnreadable) },
            left.ToArray());
    }

    [TestMethod]
    [DataRow(false, 1, 1, false, DisplayName = "Scanned, one program: no guess to confirm")]
    [DataRow(false, 2, 1, true, DisplayName = "Scanned, several programs: best guess")]
    [DataRow(false, 0, 0, true, DisplayName = "No main entry: needs a program")]
    [DataRow(true, 3, 1, false, DisplayName = "Confirmed by the user")]
    public void NeedsProgramConfirmation_MatchesPleaseConfirmStatus(bool confirmed, int candidates, int entries, bool expected)
    {
        var game = new Game
        {
            Confirmed = confirmed,
            CandidateExes = Enumerable.Range(1, candidates).Select(i => $"p{i}.exe").ToList(),
            Entries = Enumerable.Range(1, entries).Select(i => new LaunchEntry("G", $"p{i}.exe")).ToList(),
        };

        Assert.AreEqual(expected, game.NeedsProgramConfirmation, "NeedsProgramConfirmation");
        Assert.AreEqual(expected ? GameStatus.NeedsConfirmation : GameStatus.Ok, LibraryMerger.StatusFor(game), "StatusFor uses the same test");
    }

    [TestMethod]
    public void NeedsProgramConfirmation_DoesNotDependOnMissingStatus()
    {
        var game = new Game { Status = GameStatus.Missing, CandidateExes = ["a.exe", "b.exe"], Entries = [new LaunchEntry("G", "a.exe")] };

        Assert.IsTrue(game.NeedsProgramConfirmation, "A missing game with several programs is still a guess.");
    }
}
