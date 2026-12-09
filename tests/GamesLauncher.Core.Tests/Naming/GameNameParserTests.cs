using GamesLauncher.Core.Naming;

namespace GamesLauncher.Core.Tests.Naming;

[TestClass]
public class GameNameParserTests
{
    [TestMethod]
    [DataRow("AGNow-2.3.21", "AGNow", "2.3.21")]
    [DataRow("FreightFate-v1.9.7-windows-portable", "FreightFate", "1.9.7")]
    [DataRow("wickets-1.3.0-windows-x64", "wickets", "1.3.0")]
    [DataRow("PuertoBravo_v1.8.3", "PuertoBravo", "1.8.3")]
    [DataRow("SuperLiam_windows", "SuperLiam", null)]
    [DataRow("Persona.4.Golden.Access.v2.0.0", "Persona 4 Golden Access", "2.0.0")]
    [DataRow("AudioDefence-Win-26.09.26-1", "AudioDefence", "26.09.26-1")]
    [DataRow("Super Liam", "Super Liam", null)]
    public void Parse_KnownFolders(string folder, string display, string? version)
    {
        var parsed = GameNameParser.Parse(folder);

        Assert.AreEqual(display, parsed.DisplayName);
        Assert.AreEqual(version, parsed.Version);
    }

    [TestMethod]
    public void Parse_ArabicAndSpaces_Unchanged()
    {
        var parsed = GameNameParser.Parse("لعبة الصوت");

        Assert.AreEqual("لعبة الصوت", parsed.DisplayName);
        Assert.IsNull(parsed.Version);
    }

    [TestMethod]
    public void ToNameKey_StripsPunctuationAndCase()
    {
        Assert.AreEqual("freightfate", GameNameParser.ToNameKey("Freight Fate!"));
    }
}
