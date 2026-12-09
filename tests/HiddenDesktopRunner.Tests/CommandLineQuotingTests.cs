using System.Runtime.InteropServices;
using HiddenDesktopRunner;

namespace HiddenDesktopRunner.Tests;

[TestClass]
public partial class CommandLineQuotingTests
{
    [TestMethod]
    [DataRow("abc", "abc")]
    [DataRow("", "\"\"")]
    [DataRow("a b", "\"a b\"")]
    [DataRow("a\tb", "\"a\tb\"")]
    [DataRow("a\"b", "\"a\\\"b\"")]
    [DataRow(@"a\b", @"a\b")]
    [DataRow(@"a\\b", @"a\\b")]
    [DataRow(@"C:\games launcher\", "\"C:\\games launcher\\\\\"")]
    [DataRow("a\\\"b", "\"a\\\\\\\"b\"")]
    [DataRow("echo hidden-ok & exit 3", "\"echo hidden-ok & exit 3\"")]
    public void QuoteArgument_FollowsCommandLineToArgvRules(string argument, string expected)
    {
        Assert.AreEqual(expected, CommandLineQuoting.QuoteArgument(argument));
    }

    [TestMethod]
    [DataRow("dotnet", "dotnet")]
    [DataRow(@"C:\games launcher\tool.exe", "\"C:\\games launcher\\tool.exe\"")]
    [DataRow(@"C:\tools\", @"C:\tools\")]
    public void QuoteProgram_QuotesOnlyWhenNeeded(string program, string expected)
    {
        Assert.AreEqual(expected, CommandLineQuoting.QuoteProgram(program));
    }

    [TestMethod]
    [DataRow("a\"b.exe")]
    [DataRow("")]
    public void QuoteProgram_RejectsNamesThatCannotBeQuoted(string program)
    {
        Assert.ThrowsExactly<ArgumentException>(() => CommandLineQuoting.QuoteProgram(program));
    }

    [TestMethod]
    public void Build_JoinsProgramAndArgumentsWithSpaces()
    {
        var line = CommandLineQuoting.Build("cmd", ["/c", "echo hidden-ok & exit 3"]);

        Assert.AreEqual("cmd /c \"echo hidden-ok & exit 3\"", line);
    }

    [TestMethod]
    public void Build_RoundTripsThroughCommandLineToArgvW()
    {
        string program = @"C:\Program Files\dotnet\dotnet.exe";
        string[] arguments =
        [
            "test",
            @"C:\Users\someone\projects\games launcher\tests\GamesLauncher.UiTests",
            "",
            "say \"hi\"",
            @"trailing\",
            @"trailing space\ ",
            @"two\\",
            "\\\"",
            "a\\\\\"b",
            "tab\there",
            "لعبة الصوت",
        ];

        var line = CommandLineQuoting.Build(program, arguments);
        var parsed = ParseWithWindows(line);

        CollectionAssert.AreEqual(new[] { program }.Concat(arguments).ToArray(), parsed);
    }

    private static string[] ParseWithWindows(string commandLine)
    {
        nint argv = CommandLineToArgvW(commandLine, out int count);
        Assert.AreNotEqual(nint.Zero, argv, "CommandLineToArgvW failed");
        try
        {
            var result = new string[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * nint.Size))!;
            }

            return result;
        }
        finally
        {
            LocalFree(argv);
        }
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CommandLineToArgvW(string commandLine, out int count);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
