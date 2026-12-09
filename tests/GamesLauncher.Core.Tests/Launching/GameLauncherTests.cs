using System.ComponentModel;
using System.Diagnostics;
using GamesLauncher.Core.Launching;
using GamesLauncher.Core.Model;
using GamesLauncher.Core.Tests.Fixtures;

namespace GamesLauncher.Core.Tests.Launching;

[TestClass]
public class GameLauncherTests
{
    private sealed class RecordingStarter : IProcessStarter
    {
        public List<ProcessStartInfo> Started { get; } = [];
        public Exception? ToThrow { get; set; }

        public void Start(ProcessStartInfo info)
        {
            if (ToThrow is not null) throw ToThrow;
            Started.Add(info);
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private static GameLauncher Make(RecordingStarter starter, bool hasAssociation = true) =>
        new(starter, new FixedClock(Now), _ => hasAssociation);

    private static Game GameIn(string folder) => new() { FolderPath = folder };

    [TestMethod]
    public void Launch_SetsWorkingFolderToExeFolder()
    {
        using var tree = FixtureTree.Create("Game/bin/play.exe");
        var starter = new RecordingStarter();
        var game = GameIn("Game");

        var result = Make(starter).Launch(game, new LaunchEntry("Play", @"bin\play.exe"), tree.Root);

        Assert.AreEqual(LaunchOutcome.Started, result.Outcome);
        var info = starter.Started.Single();
        Assert.IsTrue(info.UseShellExecute);
        Assert.AreEqual(Path.Combine(tree.Root, "Game", "bin", "play.exe"), info.FileName);
        Assert.AreEqual(Path.Combine(tree.Root, "Game", "bin"), info.WorkingDirectory);
    }

    [TestMethod]
    public void Launch_WorkingFolderOverride_Used()
    {
        using var tree = FixtureTree.Create("Game/bin/play.exe");
        var starter = new RecordingStarter();
        var game = GameIn("Game");

        Make(starter).Launch(game, new LaunchEntry("Play", @"bin\play.exe", null, "data"), tree.Root);
        Assert.AreEqual(Path.Combine(tree.Root, "Game", "data"), starter.Started[0].WorkingDirectory);

        var rooted = Path.Combine(tree.Root, "elsewhere");
        Make(starter).Launch(game, new LaunchEntry("Play", @"bin\play.exe", null, rooted), tree.Root);
        Assert.AreEqual(rooted, starter.Started[1].WorkingDirectory);
    }

    [TestMethod]
    public void Launch_PassesArguments()
    {
        using var tree = FixtureTree.Create("Game/play.exe");
        var starter = new RecordingStarter();

        Make(starter).Launch(GameIn("Game"), new LaunchEntry("Play", "play.exe", "-fast -x"), tree.Root);

        Assert.AreEqual("-fast -x", starter.Started.Single().Arguments);
    }

    [TestMethod]
    public void Launch_ExeMissing_ReturnsNotFound()
    {
        using var tree = FixtureTree.Create("Game/readme.txt");
        var starter = new RecordingStarter();
        var game = GameIn("Game");

        var result = Make(starter).Launch(game, new LaunchEntry("Play", "play.exe"), tree.Root);

        Assert.AreEqual(LaunchOutcome.NotFound, result.Outcome);
        Assert.AreEqual(0, starter.Started.Count);
        Assert.IsNull(game.LastPlayed);
    }

    [TestMethod]
    public void Launch_StarterThrowsWin32_ReturnsFailed()
    {
        using var tree = FixtureTree.Create("Game/play.exe");
        var starter = new RecordingStarter { ToThrow = new Win32Exception("Access is denied") };
        var game = GameIn("Game");

        var result = Make(starter).Launch(game, new LaunchEntry("Play", "play.exe"), tree.Root);

        Assert.AreEqual(LaunchOutcome.Failed, result.Outcome);
        Assert.AreEqual("Access is denied", result.Detail);
        Assert.IsNull(game.LastPlayed);
    }

    [TestMethod]
    public void Launch_StarterThrowsWin32_ReportsWindowsErrorCode()
    {
        using var tree = FixtureTree.Create("Game/play.exe");
        var starter = new RecordingStarter { ToThrow = new Win32Exception(5, "Access is denied") };

        var result = Make(starter).Launch(GameIn("Game"), new LaunchEntry("Play", "play.exe"), tree.Root);

        Assert.AreEqual(LaunchOutcome.Failed, result.Outcome);
        Assert.AreEqual(5, result.ErrorCode, "The app turns the Windows error code into plain words.");
    }

    /// <summary>
    /// With no games folder, a relative game folder is missing. It is never looked for in the
    /// working directory, even when the working directory has a folder of that name.
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [DataRow(null)]
    [DataRow("")]
    public void RelativeFolderWithoutRoot_NotFound_EvenInWorkingDirectory(string? gamesRoot)
    {
        using var tree = FixtureTree.Create("Game/play.exe", "Game/readme.txt");
        string before = Environment.CurrentDirectory;
        Environment.CurrentDirectory = tree.Root;
        try
        {
            var starter = new RecordingStarter();
            var game = GameIn("Game");
            GameLauncher launcher = Make(starter);

            Assert.AreEqual(LaunchOutcome.NotFound, launcher.Launch(game, new LaunchEntry("Play", "play.exe"), gamesRoot).Outcome, "Launch");
            Assert.AreEqual(LaunchOutcome.NotFound, launcher.OpenDocument(game, "readme.txt", gamesRoot).Outcome, "OpenDocument");
            Assert.AreEqual(LaunchOutcome.NotFound, launcher.OpenFolder(game, gamesRoot).Outcome, "OpenFolder");
            Assert.AreEqual(0, starter.Started.Count, "Nothing may be started from the working directory.");
            Assert.IsNull(game.LastPlayed);
        }
        finally
        {
            Environment.CurrentDirectory = before;
        }
    }

    [TestMethod]
    public void Launch_Success_SetsLastPlayed()
    {
        using var tree = FixtureTree.Create("Game/play.exe");
        var game = GameIn("Game");

        Make(new RecordingStarter()).Launch(game, new LaunchEntry("Play", "play.exe"), tree.Root);

        Assert.AreEqual(Now, game.LastPlayed);
    }

    [TestMethod]
    public void OpenDocument_Markdown_UsesNotepad()
    {
        using var tree = FixtureTree.Create("Game/readme.md");
        var starter = new RecordingStarter();

        var result = Make(starter, hasAssociation: true).OpenDocument(GameIn("Game"), "readme.md", tree.Root);

        Assert.AreEqual(LaunchOutcome.Started, result.Outcome);
        var info = starter.Started.Single();
        Assert.AreEqual("notepad.exe", info.FileName);
        Assert.AreEqual("\"" + Path.Combine(tree.Root, "Game", "readme.md") + "\"", info.Arguments);
    }

    [TestMethod]
    public void OpenDocument_NoRegisteredProgram_UsesNotepad()
    {
        using var tree = FixtureTree.Create("Game/notes.xyz");
        var starter = new RecordingStarter();

        Make(starter, hasAssociation: false).OpenDocument(GameIn("Game"), "notes.xyz", tree.Root);

        Assert.AreEqual("notepad.exe", starter.Started.Single().FileName);
    }

    [TestMethod]
    public void OpenDocument_RegisteredProgram_OpensFileDirectly()
    {
        using var tree = FixtureTree.Create("Game/manual.pdf");
        var starter = new RecordingStarter();

        Make(starter, hasAssociation: true).OpenDocument(GameIn("Game"), "manual.pdf", tree.Root);

        var info = starter.Started.Single();
        Assert.IsTrue(info.UseShellExecute);
        Assert.AreEqual(Path.Combine(tree.Root, "Game", "manual.pdf"), info.FileName);
    }

    [TestMethod]
    public void OpenDocument_Missing_ReturnsNotFound()
    {
        using var tree = FixtureTree.Create("Game/other.txt");
        var starter = new RecordingStarter();

        var result = Make(starter).OpenDocument(GameIn("Game"), "readme.txt", tree.Root);

        Assert.AreEqual(LaunchOutcome.NotFound, result.Outcome);
        Assert.AreEqual(0, starter.Started.Count);
    }

    [TestMethod]
    public void OpenWebsite_RejectsNonHttp()
    {
        var starter = new RecordingStarter();
        var launcher = Make(starter);

        foreach (var bad in new[] { "file:///c:/x.exe", "javascript:alert(1)", "ftp://a.b/c", "not a url", "", "example.com" })
        {
            Assert.AreEqual(LaunchOutcome.Failed, launcher.OpenWebsite(bad).Outcome, bad);
        }

        Assert.AreEqual(0, starter.Started.Count);

        Assert.AreEqual(LaunchOutcome.Started, launcher.OpenWebsite("https://example.com/game").Outcome);
        Assert.AreEqual(1, starter.Started.Count);
    }

    [TestMethod]
    public void OpenFolder_StartsFolderPath_OrNotFound()
    {
        using var tree = FixtureTree.Create("Game/play.exe");
        var starter = new RecordingStarter();
        var launcher = Make(starter);

        var ok = launcher.OpenFolder(GameIn("Game"), tree.Root);
        var missing = launcher.OpenFolder(GameIn("Nope"), tree.Root);

        Assert.AreEqual(LaunchOutcome.Started, ok.Outcome);
        Assert.AreEqual(Path.Combine(tree.Root, "Game"), starter.Started.Single().FileName);
        Assert.IsTrue(starter.Started.Single().UseShellExecute);
        Assert.AreEqual(LaunchOutcome.NotFound, missing.Outcome);
    }

    [TestMethod]
    public void OpenDocument_ExecutableExtensions_UseNotepad()
    {
        using var tree = FixtureTree.Create("Game/a.exe", "Game/b.BAT", "Game/c.lnk", "Game/d.ps1", "Game/e.js");
        var starter = new RecordingStarter();
        var launcher = Make(starter, hasAssociation: true);

        foreach (var name in new[] { "a.exe", "b.BAT", "c.lnk", "d.ps1", "e.js" })
        {
            launcher.OpenDocument(GameIn("Game"), name, tree.Root);
        }

        Assert.AreEqual(5, starter.Started.Count);
        Assert.IsTrue(starter.Started.All(i => i.FileName == "notepad.exe"));
    }

    [TestMethod]
    public void OpenDocument_TypesNotOnTheDocumentList_UseNotepad_EvenWithARegisteredProgram()
    {
        // Allowlist: anything that is not a known document type (scripts, shortcuts, web links,
        // HTML applications, files with no extension...) opens as text, never through its handler.
        string[] names = ["a.hta", "b.url", "c.wsf", "d.cpl", "e.jar", "f.xyz", "noextension", "g.msc", "h.reg"];
        using var tree = FixtureTree.Create(names.Select(n => "Game/" + n).ToArray());
        var starter = new RecordingStarter();
        var launcher = Make(starter, hasAssociation: true);

        foreach (var name in names)
        {
            Assert.AreEqual(LaunchOutcome.Started, launcher.OpenDocument(GameIn("Game"), name, tree.Root).Outcome, name);
        }

        Assert.AreEqual(names.Length, starter.Started.Count);
        Assert.IsTrue(starter.Started.All(i => i.FileName == "notepad.exe"));
    }

    [TestMethod]
    [DataRow("readme.txt")]
    [DataRow("manual.PDF")]
    [DataRow("page.htm")]
    [DataRow("page.html")]
    [DataRow("help.chm")]
    [DataRow("notes.rtf")]
    [DataRow("guide.doc")]
    [DataRow("guide.docx")]
    public void OpenDocument_DocumentTypes_OpenInTheirOwnProgram(string name)
    {
        using var tree = FixtureTree.Create("Game/" + name);
        var starter = new RecordingStarter();

        Make(starter, hasAssociation: true).OpenDocument(GameIn("Game"), name, tree.Root);

        Assert.AreEqual(Path.Combine(tree.Root, "Game", name), starter.Started.Single().FileName);
    }

    [TestMethod]
    public void OpenDocument_DocumentTypeWithoutRegisteredProgram_UsesNotepad()
    {
        using var tree = FixtureTree.Create("Game/manual.pdf");
        var starter = new RecordingStarter();

        Make(starter, hasAssociation: false).OpenDocument(GameIn("Game"), "manual.pdf", tree.Root);

        Assert.AreEqual("notepad.exe", starter.Started.Single().FileName);
    }

    [TestMethod]
    public void HasRegisteredProgram_RealCheck_TxtTrue_UnknownFalse()
    {
        Assert.IsTrue(GameLauncher.HasRegisteredProgram(".txt"));
        Assert.IsFalse(GameLauncher.HasRegisteredProgram(".glzzq"));
    }
}
