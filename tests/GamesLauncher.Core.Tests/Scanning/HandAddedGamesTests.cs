using GamesLauncher.Core.Model;
using GamesLauncher.Core.Scanning;
using GamesLauncher.Core.Tests.Fixtures;

namespace GamesLauncher.Core.Tests.Scanning;

[TestClass]
public class HandAddedGamesTests
{
    [TestMethod]
    public void Create_InsideGamesRoot_StoresRelativeFolderAndConfirmedEntry()
    {
        using var tree = FixtureTree.Create("Odd Game 1.2/lib/OddGame.exe");
        string folder = Path.Combine(tree.Root, "Odd Game 1.2");
        string exe = Path.Combine(folder, "lib", "OddGame.exe");

        Game game = HandAddedGames.Create(folder, exe, tree.Root, ["readme.txt", "manual.txt"]);

        Assert.AreNotEqual(Guid.Empty, game.Id);
        Assert.AreEqual("Odd Game", game.DisplayName);
        Assert.AreEqual("oddgame", game.NameKey);
        Assert.AreEqual("1.2", game.DetectedVersion);
        Assert.AreEqual("Odd Game 1.2", game.FolderPath);
        Assert.IsTrue(game.AddedByHand);
        Assert.IsTrue(game.Confirmed);
        Assert.AreEqual(GameStatus.Ok, game.Status);
        CollectionAssert.AreEqual(new[] { new LaunchEntry("Odd Game", @"lib\OddGame.exe") }, game.Entries);
        CollectionAssert.AreEqual(new[] { @"lib\OddGame.exe" }, game.CandidateExes);
        Assert.AreEqual("readme.txt", game.ReadmeRelativePath);
        CollectionAssert.AreEqual(new[] { "manual.txt" }, game.OtherDocuments);
    }

    [TestMethod]
    public void Create_OutsideGamesRoot_StoresFullFolder()
    {
        using var root = FixtureTree.Create("Alpha/alpha.exe");
        using var outside = FixtureTree.Create("Beta Racer/BetaRacer.exe");
        string folder = Path.Combine(outside.Root, "Beta Racer");

        Game game = HandAddedGames.Create(folder, Path.Combine(folder, "BetaRacer.exe"), root.Root, []);

        Assert.AreEqual(FolderPaths.Canonical(folder), game.FolderPath);
        Assert.AreEqual("Beta Racer", game.DisplayName);
        CollectionAssert.AreEqual(new[] { new LaunchEntry("Beta Racer", "BetaRacer.exe") }, game.Entries);
        Assert.IsNull(game.ReadmeRelativePath);
        Assert.IsEmpty(game.OtherDocuments);
    }

    [TestMethod]
    public void Create_NoGamesRoot_StoresFullFolder()
    {
        using var outside = FixtureTree.Create("Beta Racer/BetaRacer.exe");
        string folder = Path.Combine(outside.Root, "Beta Racer");

        Game game = HandAddedGames.Create(folder, Path.Combine(folder, "BetaRacer.exe"), null, []);

        Assert.AreEqual(FolderPaths.Canonical(folder), game.FolderPath);
    }

    [TestMethod]
    public void Create_GamesRootAndProgramInDifferentNameForms_StillRelative()
    {
        using var tree = FixtureTree.Create("A Rather Long Game Name/game.exe");
        string longRoot = FolderPaths.Canonical(tree.Root);
        string folder = Path.Combine(longRoot, "A Rather Long Game Name");

        // The stored games folder may be a short (8.3) path, as the temp folder is on some machines,
        // while the Open dialog gives long paths.
        Game game = HandAddedGames.Create(folder, Path.Combine(folder, "game.exe"), ShortForm(tree.Root), []);

        Assert.AreEqual("A Rather Long Game Name", game.FolderPath);
    }

    [TestMethod]
    public void FindByFolder_ShortGamesRootAndLongFolder_FindsIt()
    {
        using var tree = FixtureTree.Create("A Rather Long Game Name/game.exe");
        var game = new Game { Id = Guid.NewGuid(), DisplayName = "Long", FolderPath = "A Rather Long Game Name" };
        var library = new Library { GamesRoot = ShortForm(tree.Root), Games = [game] };

        Assert.AreSame(game, HandAddedGames.FindByFolder(library, Path.Combine(FolderPaths.Canonical(tree.Root), "A Rather Long Game Name")));
    }

    [TestMethod]
    public void Create_FolderIsTheGamesRootItself_StoresFullFolder()
    {
        using var root = FixtureTree.Create("loose.exe");

        Game game = HandAddedGames.Create(root.Root, Path.Combine(root.Root, "loose.exe"), root.Root, []);

        Assert.AreEqual(FolderPaths.Canonical(root.Root), game.FolderPath);
        Assert.AreEqual("loose.exe", game.Entries[0].ExeRelativePath);
    }

    [TestMethod]
    public void Create_FolderNameGivesNoName_UsesProgramName()
    {
        Game game = HandAddedGames.Create(@"D:\", @"D:\Space Rescue.exe", null, []);

        Assert.AreEqual("Space Rescue", game.DisplayName);
        Assert.AreEqual(@"D:\", game.FolderPath);
    }

    [TestMethod]
    public void Create_ProgramOutsideTheFolder_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => HandAddedGames.Create(@"C:\Games\Alpha", @"C:\Games\Beta\beta.exe", @"C:\Games", []));
    }

    [TestMethod]
    public void FindByFolder_RelativeGameAndFullPath_FindsIt()
    {
        var alpha = new Game { Id = Guid.NewGuid(), DisplayName = "Alpha", FolderPath = "Alpha" };
        var library = new Library { GamesRoot = @"C:\Games", Games = [alpha] };

        Assert.AreSame(alpha, HandAddedGames.FindByFolder(library, @"c:\games\ALPHA\"));
        Assert.IsNull(HandAddedGames.FindByFolder(library, @"C:\Games\Alpha 2"));
        Assert.IsNull(HandAddedGames.FindByFolder(library, @"C:\Other\Alpha"));
    }

    [TestMethod]
    public void FindByFolder_FullPathGame_FindsIt()
    {
        var beta = new Game { Id = Guid.NewGuid(), DisplayName = "Beta", FolderPath = @"D:\Elsewhere\Beta" };
        var library = new Library { GamesRoot = @"C:\Games", Games = [beta] };

        Assert.AreSame(beta, HandAddedGames.FindByFolder(library, @"D:\Elsewhere\Beta"));
    }

    [TestMethod]
    public void FindByFolder_RelativeGameWithoutGamesRoot_FindsNothing()
    {
        var alpha = new Game { Id = Guid.NewGuid(), DisplayName = "Alpha", FolderPath = "Alpha" };
        var library = new Library { GamesRoot = null, Games = [alpha] };

        Assert.IsNull(HandAddedGames.FindByFolder(library, @"C:\Games\Alpha"));
    }

    // Helpers.

    /// <summary>The short (8.3) form of an existing path, or the path itself when the volume makes none.</summary>
    private static string ShortForm(string path)
    {
        var buffer = new System.Text.StringBuilder(1024);
        return GetShortPathNameW(path, buffer, (uint)buffer.Capacity) == 0 ? path : buffer.ToString();
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint GetShortPathNameW(string longPath, System.Text.StringBuilder shortPath, uint bufferLength);
}
