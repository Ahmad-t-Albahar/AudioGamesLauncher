namespace GamesLauncher.Core.Tests.Fixtures;

[TestClass]
public class FixtureTreeTests
{
    [TestMethod]
    public void Create_MakesFilesAndDisposeRemovesRoot()
    {
        string root;

        using (var tree = FixtureTree.Create("Game-1.0/Game/game.exe", "Game-1.0\\Game\\readme.txt"))
        {
            tree.AddFile("Game-1.0/data/big.bin", 5);
            root = tree.Root;

            Assert.IsTrue(Directory.Exists(root));
            Assert.AreEqual(0, new FileInfo(Path.Combine(root, "Game-1.0", "Game", "game.exe")).Length);
            Assert.IsTrue(File.Exists(Path.Combine(root, "Game-1.0", "Game", "readme.txt")));
            Assert.AreEqual(5, new FileInfo(Path.Combine(root, "Game-1.0", "data", "big.bin")).Length);
        }

        Assert.IsFalse(Directory.Exists(root));
    }

    [TestMethod]
    public void RealFolderFixtures_Build_CreatesKeyPaths()
    {
        using var tree = RealFolderFixtures.Build();
        var persona = Path.Combine(tree.Root, "Persona.4.Golden.Access.v2.0.0", "Persona 4 Golden Access v2.0.0");

        Assert.IsTrue(File.Exists(Path.Combine(persona, "README.md")));
        Assert.IsTrue(File.Exists(Path.Combine(persona, "Reloaded-II Setup.exe")));
        Assert.IsTrue(File.Exists(Path.Combine(persona, "Apps", "p4g.exe")));
        Assert.IsFalse(File.Exists(Path.Combine(persona, "Apps", "README.md")));
        Assert.AreEqual(5000, new FileInfo(Path.Combine(tree.Root, "PuertoBravo_v1.8.3", "PuertoBravo.exe")).Length);
    }
}
