using GamesLauncher.Core.Editing;

namespace GamesLauncher.Core.Tests.Editing;

[TestClass]
public class DetailsRulesTests
{
    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public void TryNormalizeWebsite_Empty_IsValidAndMeansNoWebsite(string text)
    {
        Assert.IsTrue(DetailsRules.TryNormalizeWebsite(text, out string? website));
        Assert.IsNull(website);
    }

    [TestMethod]
    [DataRow("https://example.org/game", "https://example.org/game")]
    [DataRow("http://example.org", "http://example.org")]
    [DataRow("  https://example.org/a?b=c  ", "https://example.org/a?b=c")]
    [DataRow("HTTPS://Example.org", "HTTPS://Example.org")]
    public void TryNormalizeWebsite_AbsoluteHttpOrHttps_IsKeptTrimmed(string text, string expected)
    {
        Assert.IsTrue(DetailsRules.TryNormalizeWebsite(text, out string? website));
        Assert.AreEqual(expected, website);
    }

    [TestMethod]
    [DataRow("example.org")]
    [DataRow("www.example.org/game")]
    [DataRow("ftp://example.org")]
    [DataRow("file:///C:/Games/readme.txt")]
    [DataRow("javascript:alert(1)")]
    [DataRow("mailto:someone@example.org")]
    [DataRow("http://")]
    [DataRow("not a website")]
    [DataRow(@"C:\Games\site.html")]
    public void TryNormalizeWebsite_AnythingElse_IsInvalid(string text)
    {
        Assert.IsFalse(DetailsRules.TryNormalizeWebsite(text, out string? website));
        Assert.IsNull(website);
    }

    [TestMethod]
    [DataRow(@"C:\Games\Alpha", @"C:\Games\Alpha\Alpha.exe", "Alpha.exe")]
    [DataRow(@"C:\Games\Alpha", @"C:\Games\Alpha\Bin\x64\Alpha.exe", @"Bin\x64\Alpha.exe")]
    [DataRow(@"C:\Games\Alpha\", @"C:\Games\Alpha\Docs\readme.txt", @"Docs\readme.txt")]
    [DataRow(@"C:\Games\Alpha", @"c:\games\alpha\ALPHA.EXE", "ALPHA.EXE")]
    public void TryMakeRelative_InsideGameFolder_GivesPathInsideIt(string gameFolder, string chosen, string expected)
    {
        Assert.IsTrue(DetailsRules.TryMakeRelative(gameFolder, chosen, out string? relative));
        Assert.AreEqual(expected, relative);
    }

    [TestMethod]
    [DataRow(@"C:\Games\Alpha", @"C:\Games\Alpha2\Alpha.exe")]
    [DataRow(@"C:\Games\Alpha", @"C:\Games\Beta\Beta.exe")]
    [DataRow(@"C:\Games\Alpha", @"C:\Games\Alpha")]
    [DataRow(@"C:\Games\Alpha", @"C:\Games\other.exe")]
    [DataRow(@"C:\Games\Alpha", @"D:\Alpha\Alpha.exe")]
    public void TryMakeRelative_OutsideGameFolder_IsRefused(string gameFolder, string chosen)
    {
        Assert.IsFalse(DetailsRules.TryMakeRelative(gameFolder, chosen, out string? relative));
        Assert.IsNull(relative);
    }
}
