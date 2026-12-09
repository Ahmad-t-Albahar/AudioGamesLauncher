using System.Globalization;
using GamesLauncher.Core.Detection;
using GamesLauncher.Core.Tests.Fixtures;

namespace GamesLauncher.Core.Tests.Detection;

[TestClass]
public class DocumentDetectorTests
{
    private static readonly CultureInfo English = new("en");
    private static readonly CultureInfo Spanish = new("es");

    private static IReadOnlyList<string> Detect(FixtureTree tree, string folderName, CultureInfo culture) =>
        DocumentDetector.Detect(Path.Combine(tree.Root, folderName), culture);

    [TestMethod]
    public void Detect_AGNow_Readme()
    {
        using var tree = RealFolderFixtures.Build();
        var docs = Detect(tree, "AGNow-2.3.21", English);

        Assert.AreEqual("AGNow\\readme.txt", docs[0]);
    }

    [TestMethod]
    public void Detect_FreightFate_HtmlManualBeforeMd()
    {
        using var tree = RealFolderFixtures.Build();
        var docs = Detect(tree, "FreightFate-v1.9.7-windows-portable", English);

        Assert.AreEqual("FreightFate\\USER_MANUAL.html", docs[0]);
        Assert.AreEqual("FreightFate\\USER_MANUAL.md", docs[1]);
    }

    [TestMethod]
    public void Detect_PuertoBravo_EnglishFirst_SkipsLib()
    {
        using var tree = RealFolderFixtures.Build();
        var docs = Detect(tree, "PuertoBravo_v1.8.3", English);

        Assert.AreEqual("README_en.txt", docs[0]);
        Assert.IsFalse(docs.Any(d => d.StartsWith("lib\\", StringComparison.OrdinalIgnoreCase)));
        Assert.IsTrue(docs.ToList().IndexOf("data\\docs\\manual_en.html") < docs.ToList().IndexOf("data\\docs\\manual_es.html"));
    }

    [TestMethod]
    public void Detect_PuertoBravo_SpanishCulture()
    {
        using var tree = RealFolderFixtures.Build();
        var docs = Detect(tree, "PuertoBravo_v1.8.3", Spanish).ToList();

        Assert.IsTrue(docs.IndexOf("LEEME.txt") < docs.IndexOf("README_en.txt"));
        Assert.IsTrue(docs.IndexOf("data\\docs\\manual_es.html") < docs.IndexOf("data\\docs\\manual_en.html"));
    }

    [TestMethod]
    public void Detect_Beatstar_FindsReadmeUnderResources()
    {
        using var tree = RealFolderFixtures.Build();
        var docs = Detect(tree, "beat_windows", English);

        CollectionAssert.Contains(docs.ToList(), "resources\\app.asar.unpacked\\readme.html");
    }

    [TestMethod]
    public void Detect_Wickets_ChangelogNotIncluded()
    {
        using var tree = RealFolderFixtures.Build();
        var docs = Detect(tree, "AGNow-2.3.21", English).Concat(Detect(tree, "FreightFate-v1.9.7-windows-portable", English));

        Assert.IsFalse(docs.Any(d => d.Contains("changelog", StringComparison.OrdinalIgnoreCase)));
        CollectionAssert.AreEqual(new[] { "README.md" }, Detect(tree, "wickets-1.3.0-windows-x64", English).ToArray());
    }

    [TestMethod]
    public void Detect_NoDocuments_ReturnsEmpty()
    {
        using var tree = RealFolderFixtures.Build();

        Assert.AreEqual(0, Detect(tree, "BlindDuel-1.0", English).Count);
    }
}
