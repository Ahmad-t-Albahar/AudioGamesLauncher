using GamesLauncher.Core.Detection;
using GamesLauncher.Core.Tests.Fixtures;

namespace GamesLauncher.Core.Tests.Detection;

[TestClass]
public class ExeDetectorTests
{
    private static string[] DetectPaths(FixtureTree tree, string folderName) =>
        ExeDetector.Detect(Path.Combine(tree.Root, folderName)).Ranked.Select(c => c.RelativePath).ToArray();

    [TestMethod]
    public void Detect_AGNow_SingleNestedExe()
    {
        using var tree = RealFolderFixtures.Build();
        var result = ExeDetector.Detect(Path.Combine(tree.Root, "AGNow-2.3.21"));

        CollectionAssert.AreEqual(new[] { "AGNow\\agnow.exe" }, result.Ranked.Select(c => c.RelativePath).ToArray());
    }

    [TestMethod]
    public void Detect_PuertoBravo_GameFirstOfFour()
    {
        using var tree = RealFolderFixtures.Build();
        var result = ExeDetector.Detect(Path.Combine(tree.Root, "PuertoBravo_v1.8.3"));

        Assert.AreEqual("PuertoBravo.exe", result.Ranked[0].RelativePath);
        Assert.AreEqual(4, result.Ranked.Count);
    }

    [TestMethod]
    public void Detect_Re3_ReleaseBeforeDebug()
    {
        using var tree = RealFolderFixtures.Build();
        var ranked = DetectPaths(tree, "win-amd64-librw_gl3_glfw-oal");

        Assert.AreEqual("Release\\re3.exe", ranked[0]);
    }

    [TestMethod]
    public void Detect_JMaster_IgnoresBundledPython()
    {
        using var tree = RealFolderFixtures.Build();

        CollectionAssert.AreEqual(new[] { "JMaster Duel Bot.exe" }, DetectPaths(tree, "JMaster.Duel.Bot"));
    }

    [TestMethod]
    public void Detect_Persona_IgnoresSetup()
    {
        using var tree = RealFolderFixtures.Build();

        CollectionAssert.AreEqual(
            new[] { "Persona 4 Golden Access v2.0.0\\Apps\\p4g.exe" },
            DetectPaths(tree, "Persona.4.Golden.Access.v2.0.0"));
    }

    [TestMethod]
    public void Detect_BlindDuel_NoCandidates()
    {
        using var tree = RealFolderFixtures.Build();
        var result = ExeDetector.Detect(Path.Combine(tree.Root, "BlindDuel-1.0"));

        Assert.AreEqual(0, result.Ranked.Count);
    }

    [TestMethod]
    public void Detect_StopsBelowMaxDepth()
    {
        using var tree = FixtureTree.Create("Game/a/b/c/ok.exe", "Game/a/b/c/d/deep.exe");

        CollectionAssert.AreEqual(new[] { "a\\b\\c\\ok.exe" }, DetectPaths(tree, "Game"));
    }

    [TestMethod]
    public void PathRules_BundledFolderAndNonGameNames()
    {
        Assert.IsTrue(PathRules.IsInBundledFolder("Tools\\Python\\python.exe"));
        Assert.IsTrue(PathRules.IsInBundledFolder("a\\NODE_MODULES\\x.exe"));
        Assert.IsFalse(PathRules.IsInBundledFolder("PythonGame\\game.exe"));
        Assert.IsFalse(PathRules.IsInBundledFolder("python.exe"));
        Assert.IsTrue(PathRules.IsNonGameExeName("Reloaded-II Setup.exe"));
        Assert.IsTrue(PathRules.IsNonGameExeName("UNINS000.exe"));
        Assert.IsFalse(PathRules.IsNonGameExeName("game.exe"));
    }
}
