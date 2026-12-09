using HiddenDesktopRunner;

namespace HiddenDesktopRunner.Tests;

[TestClass]
public class RunnerArgumentsTests
{
    [TestMethod]
    public void Parse_CommandOnly_UsesDefaultTimeout()
    {
        var parsed = RunnerArguments.Parse(["cmd", "/c", "echo hidden-ok & exit 3"]);

        Assert.AreEqual(900, parsed.TimeoutSeconds);
        Assert.AreEqual("cmd", parsed.Program);
        CollectionAssert.AreEqual(new[] { "/c", "echo hidden-ok & exit 3" }, parsed.Arguments.ToArray());
    }

    [TestMethod]
    public void Parse_TimeoutAndSeparator()
    {
        var parsed = RunnerArguments.Parse(["--timeout-seconds", "30", "--", "dotnet", "test", "--", "x"]);

        Assert.AreEqual(30, parsed.TimeoutSeconds);
        Assert.AreEqual("dotnet", parsed.Program);
        CollectionAssert.AreEqual(new[] { "test", "--", "x" }, parsed.Arguments.ToArray());
    }

    [TestMethod]
    public void Parse_SeparatorKeepsDashedProgramArguments()
    {
        var parsed = RunnerArguments.Parse(["--", "dotnet", "--timeout-seconds", "5"]);

        Assert.AreEqual(900, parsed.TimeoutSeconds);
        Assert.AreEqual("dotnet", parsed.Program);
        CollectionAssert.AreEqual(new[] { "--timeout-seconds", "5" }, parsed.Arguments.ToArray());
    }

    [TestMethod]
    public void Parse_ArgumentsAfterProgramAreNotOptions()
    {
        var parsed = RunnerArguments.Parse(["dotnet", "--timeout-seconds", "5"]);

        Assert.AreEqual(900, parsed.TimeoutSeconds);
        CollectionAssert.AreEqual(new[] { "--timeout-seconds", "5" }, parsed.Arguments.ToArray());
    }

    [TestMethod]
    [DataRow(new string[0])]
    [DataRow(new[] { "--" })]
    [DataRow(new[] { "--timeout-seconds" })]
    [DataRow(new[] { "--timeout-seconds", "abc", "cmd" })]
    [DataRow(new[] { "--timeout-seconds", "0", "cmd" })]
    [DataRow(new[] { "--timeout-seconds", "-5", "cmd" })]
    [DataRow(new[] { "--timeout-seconds", "3000000", "cmd" })]
    [DataRow(new[] { "--unknown", "cmd" })]
    public void Parse_InvalidInput_Throws(string[] args)
    {
        Assert.ThrowsExactly<ArgumentException>(() => RunnerArguments.Parse(args));
    }
}
