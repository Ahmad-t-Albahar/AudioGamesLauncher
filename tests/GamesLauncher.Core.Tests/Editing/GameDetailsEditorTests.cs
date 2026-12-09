using GamesLauncher.Core.Editing;
using GamesLauncher.Core.Model;

namespace GamesLauncher.Core.Tests.Editing;

[TestClass]
public class GameDetailsEditorTests
{
    private const string Root = @"C:\Games";

    private static readonly Func<string, bool> AllFoldersExist = _ => true;

    private static Game Puerto() => new()
    {
        Id = Guid.NewGuid(),
        DisplayName = "Puerto Bravo",
        NameKey = "puerto bravo",
        FolderPath = "PuertoBravo-2.0",
        DetectedVersion = "2.0",
        Entries =
        [
            new LaunchEntry("Puerto Bravo", "PuertoBravo.exe", "-fullscreen", "Data"),
            new LaunchEntry("Puerto Bravo: server", @"Server\Server.exe"),
        ],
        CandidateExes = ["PuertoBravo.exe", @"Server\Server.exe", "Editor.exe"],
        ReadmeRelativePath = "readme.txt",
        OtherDocuments = ["changes.txt", "manual.html"],
        Website = "https://example.org",
        Notes = "my notes",
        Confirmed = true,
        Status = GameStatus.Ok,
        LastPlayed = new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero),
        OlderVersions = [new OlderVersion("PuertoBravo-1.0", "1.0"), new OlderVersion("PuertoBravo-0.9", "0.9")],
        DismissedFolders = ["PuertoBravo-0.5"],
    };

    [TestMethod]
    public void Draft_IsADeepCopy_TheGameIsUntouchedUntilApply()
    {
        Game game = Puerto();
        var editor = new GameDetailsEditor(game);

        editor.Draft.DisplayName = "Renamed";
        editor.Draft.Notes = "other notes";
        editor.Draft.Website = null;
        editor.Draft.Entries.Clear();
        editor.Draft.CandidateExes.Clear();
        editor.Draft.OtherDocuments.Clear();
        editor.Draft.OlderVersions.Clear();
        editor.Draft.DismissedFolders.Clear();

        Assert.AreEqual("Puerto Bravo", game.DisplayName);
        Assert.AreEqual("my notes", game.Notes);
        Assert.AreEqual("https://example.org", game.Website);
        Assert.HasCount(2, game.Entries);
        Assert.HasCount(3, game.CandidateExes);
        Assert.HasCount(2, game.OtherDocuments);
        Assert.HasCount(2, game.OlderVersions);
        Assert.HasCount(1, game.DismissedFolders);
    }

    [TestMethod]
    public void ApplyTo_CopiesTheEdits_AndKeepsIdentityAndHistory()
    {
        Game game = Puerto();
        Guid id = game.Id;
        var editor = new GameDetailsEditor(game);
        editor.Draft.DisplayName = "Puerto Bravo Deluxe";
        editor.Draft.Notes = "line one\r\nline two";
        editor.Draft.Website = "https://example.com/pb";

        editor.ApplyTo(game, Root, AllFoldersExist);

        Assert.AreEqual("Puerto Bravo Deluxe", game.DisplayName);
        Assert.AreEqual("line one\r\nline two", game.Notes);
        Assert.AreEqual("https://example.com/pb", game.Website);
        Assert.AreEqual(id, game.Id);
        Assert.AreEqual("puerto bravo", game.NameKey, "The name key matches new version folders; renaming keeps it.");
        Assert.AreEqual(new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero), game.LastPlayed);
        Assert.AreEqual("PuertoBravo-2.0", game.FolderPath);
        Assert.IsTrue(game.Confirmed);
        Assert.AreEqual(GameStatus.Ok, game.Status);
    }

    [TestMethod]
    public void ApplyTo_GivesTheGameItsOwnLists_NotTheDrafts()
    {
        Game game = Puerto();
        var editor = new GameDetailsEditor(game);
        editor.ApplyTo(game, Root, AllFoldersExist);

        editor.Draft.Entries.Clear();
        editor.Draft.OlderVersions.Clear();

        Assert.HasCount(2, game.Entries);
        Assert.HasCount(2, game.OlderVersions);
    }

    [TestMethod]
    public void ChooseMainProgram_AnotherProgram_ReplacesMainKeepsExtrasAndConfirms()
    {
        Game game = Puerto();
        game.Confirmed = false;
        game.Status = GameStatus.NeedsConfirmation;
        var editor = new GameDetailsEditor(game);

        editor.ChooseMainProgram("Editor.exe");
        editor.ApplyTo(game, Root, AllFoldersExist);

        CollectionAssert.AreEqual(
            new[] { new LaunchEntry("Puerto Bravo", "Editor.exe"), new LaunchEntry("Puerto Bravo: server", @"Server\Server.exe") },
            game.Entries,
            "The old program's arguments and working folder do not carry over to another program.");
        Assert.IsTrue(game.Confirmed, "Choosing a main program confirms it, so rescans keep it.");
        Assert.AreEqual(GameStatus.Ok, game.Status);
    }

    [TestMethod]
    public void ChooseMainProgram_SameProgram_KeepsItsArgumentsAndDoesNotConfirm()
    {
        Game game = Puerto();
        game.Confirmed = false;
        game.Status = GameStatus.NeedsConfirmation;
        var editor = new GameDetailsEditor(game);

        editor.ChooseMainProgram("puertobravo.exe");
        editor.ApplyTo(game, Root, AllFoldersExist);

        Assert.AreEqual(new LaunchEntry("Puerto Bravo", "PuertoBravo.exe", "-fullscreen", "Data"), game.Entries[0]);
        Assert.IsFalse(game.Confirmed, "Choosing the program the game already had changes nothing.");
        Assert.AreEqual(GameStatus.NeedsConfirmation, game.Status);
    }

    [TestMethod]
    public void ChooseMainProgram_AwayAndBack_KeepsArgumentsAndDoesNotConfirm()
    {
        Game game = Puerto();
        game.Confirmed = false;
        game.Status = GameStatus.NeedsConfirmation;
        var editor = new GameDetailsEditor(game);

        // A screen reader user arrows down through the combo box and back up.
        editor.ChooseMainProgram(@"Server\Server.exe");
        editor.ChooseMainProgram("Editor.exe");
        editor.ChooseMainProgram("PuertoBravo.exe");
        editor.ApplyTo(game, Root, AllFoldersExist);

        CollectionAssert.AreEqual(
            new[] { new LaunchEntry("Puerto Bravo", "PuertoBravo.exe", "-fullscreen", "Data"), new LaunchEntry("Puerto Bravo: server", @"Server\Server.exe") },
            game.Entries,
            "The main entry keeps its arguments and working folder.");
        Assert.IsFalse(game.Confirmed);
        Assert.AreEqual(GameStatus.NeedsConfirmation, game.Status);
    }

    [TestMethod]
    public void ChooseMainProgram_AwayAndBack_KeepsAnEarlierConfirmation()
    {
        Game game = Puerto();
        var editor = new GameDetailsEditor(game);

        editor.ChooseMainProgram("Editor.exe");
        editor.ChooseMainProgram("PuertoBravo.exe");
        editor.ApplyTo(game, Root, AllFoldersExist);

        Assert.AreEqual(new LaunchEntry("Puerto Bravo", "PuertoBravo.exe", "-fullscreen", "Data"), game.Entries[0]);
        Assert.IsTrue(game.Confirmed, "A game that was confirmed stays confirmed.");
    }

    [TestMethod]
    public void ChooseMainProgram_NoEntriesYet_AddsAMainEntryNamedAfterTheGame()
    {
        Game game = Puerto();
        game.Entries = [];
        game.Confirmed = false;
        game.Status = GameStatus.NeedsConfirmation;
        var editor = new GameDetailsEditor(game);
        Assert.IsNull(editor.MainProgram);

        editor.ChooseMainProgram(@"Server\Server.exe");

        Assert.AreEqual(@"Server\Server.exe", editor.MainProgram);
        editor.ApplyTo(game, Root, AllFoldersExist);
        CollectionAssert.AreEqual(new[] { new LaunchEntry("Puerto Bravo", @"Server\Server.exe") }, game.Entries);
        Assert.IsTrue(game.Confirmed);
    }

    [TestMethod]
    public void NoChoice_ApplyKeepsEmptyEntriesAndConfirmation()
    {
        Game game = Puerto();
        game.Entries = [];
        game.Confirmed = false;
        game.Status = GameStatus.NeedsConfirmation;
        var editor = new GameDetailsEditor(game);
        editor.Draft.Notes = "only notes changed";

        editor.ApplyTo(game, Root, AllFoldersExist);

        Assert.HasCount(0, game.Entries);
        Assert.IsFalse(game.Confirmed, "Only choosing a program or readme confirms the game.");
        Assert.AreEqual(GameStatus.NeedsConfirmation, game.Status);
    }

    [TestMethod]
    public void MainProgramChoices_AreTheFoundProgramsPlusTheCurrentMainIfNotFound()
    {
        Game game = Puerto();
        game.Entries[0] = new LaunchEntry("Puerto Bravo", @"Old\Launcher.exe");
        var editor = new GameDetailsEditor(game);

        CollectionAssert.AreEqual(
            new[] { "PuertoBravo.exe", @"Server\Server.exe", "Editor.exe", @"Old\Launcher.exe" },
            editor.MainProgramChoices.ToArray());

        editor.ChooseMainProgram(@"Tools\Picked.exe");
        CollectionAssert.Contains(editor.MainProgramChoices.ToList(), @"Tools\Picked.exe");
        Assert.AreEqual(@"Tools\Picked.exe", editor.MainProgram);
    }

    [TestMethod]
    public void ChooseReadme_AnotherDocument_SwapsWithTheOtherDocumentsAndConfirms()
    {
        Game game = Puerto();
        game.Confirmed = false;
        game.Status = GameStatus.NeedsConfirmation;
        var editor = new GameDetailsEditor(game);
        CollectionAssert.AreEqual(new[] { "readme.txt", "changes.txt", "manual.html" }, editor.DocumentChoices.ToArray());

        editor.ChooseReadme("manual.html");
        editor.ApplyTo(game, Root, AllFoldersExist);

        Assert.AreEqual("manual.html", game.ReadmeRelativePath);
        CollectionAssert.AreEquivalent(new[] { "readme.txt", "changes.txt" }, game.OtherDocuments);
        Assert.IsTrue(game.Confirmed, "Choosing a readme confirms the game's choices, so rescans keep them.");
    }

    [TestMethod]
    public void ChooseReadme_AwayAndBack_KeepsTheDocumentsAndDoesNotConfirm()
    {
        Game game = Puerto();
        game.Confirmed = false;
        game.Status = GameStatus.NeedsConfirmation;
        var editor = new GameDetailsEditor(game);

        editor.ChooseReadme("changes.txt");
        editor.ChooseReadme("manual.html");
        editor.ChooseReadme("readme.txt");
        editor.ApplyTo(game, Root, AllFoldersExist);

        Assert.AreEqual("readme.txt", game.ReadmeRelativePath);
        CollectionAssert.AreEqual(new[] { "changes.txt", "manual.html" }, game.OtherDocuments, "The documents keep their order.");
        Assert.IsFalse(game.Confirmed);
        Assert.AreEqual(GameStatus.NeedsConfirmation, game.Status);
    }

    [TestMethod]
    public void ChooseMainProgramBack_AfterAReadmeChange_StillConfirms()
    {
        Game game = Puerto();
        game.Confirmed = false;
        game.Status = GameStatus.NeedsConfirmation;
        var editor = new GameDetailsEditor(game);

        editor.ChooseReadme("manual.html");
        editor.ChooseMainProgram("Editor.exe");
        editor.ChooseMainProgram("PuertoBravo.exe");
        editor.ApplyTo(game, Root, AllFoldersExist);

        Assert.IsTrue(game.Confirmed, "The readme was changed, so the game's choices are confirmed.");
        Assert.AreEqual("-fullscreen", game.Entries[0].Arguments);
    }

    [TestMethod]
    public void ChooseReadme_ABrowsedDocument_BecomesTheReadme()
    {
        Game game = Puerto();
        var editor = new GameDetailsEditor(game);

        editor.ChooseReadme(@"Docs\Guide.txt");

        Assert.AreEqual(@"Docs\Guide.txt", editor.Draft.ReadmeRelativePath);
        CollectionAssert.AreEquivalent(new[] { "readme.txt", "changes.txt", "manual.html" }, editor.Draft.OtherDocuments);
        CollectionAssert.Contains(editor.DocumentChoices.ToList(), @"Docs\Guide.txt");
    }

    [TestMethod]
    public void ExtraEntries_AddRenameRemove_KeepTheMainEntryFirst()
    {
        Game game = Puerto();
        var editor = new GameDetailsEditor(game);

        editor.AddEntry(new LaunchEntry("Editor", "Editor.exe", "-mods", @"Tools"));
        CollectionAssert.AreEqual(new[] { "Puerto Bravo: server", "Editor" }, editor.ExtraEntries.Select(e => e.Name).ToArray());

        editor.RenameEntry(0, "Server");
        editor.RemoveEntry(1);
        editor.ApplyTo(game, Root, AllFoldersExist);

        CollectionAssert.AreEqual(
            new[] { new LaunchEntry("Puerto Bravo", "PuertoBravo.exe", "-fullscreen", "Data"), new LaunchEntry("Server", @"Server\Server.exe") },
            game.Entries);
    }

    [TestMethod]
    public void AddEntry_WithoutAMainProgram_IsRefused()
    {
        Game game = Puerto();
        game.Entries = [];
        var editor = new GameDetailsEditor(game);

        Assert.IsFalse(editor.HasMainProgram);
        Assert.ThrowsExactly<InvalidOperationException>(() => editor.AddEntry(new LaunchEntry("Editor", "Editor.exe")));
        Assert.HasCount(0, editor.Draft.Entries);
    }

    [TestMethod]
    public void UseOlderVersion_SwitchesFolderAndKeepsTheCurrentOneAsOlder()
    {
        Game game = Puerto();
        var editor = new GameDetailsEditor(game);
        OlderVersion older = game.OlderVersions[0];

        editor.UseOlderVersion(older, ["PuertoBravo.exe", "Setup2.exe"], ["readme.txt", "history.txt"]);
        editor.ApplyTo(game, Root, AllFoldersExist);

        Assert.AreEqual("PuertoBravo-1.0", game.FolderPath);
        Assert.AreEqual("1.0", game.DetectedVersion);
        CollectionAssert.AreEquivalent(
            new[] { new OlderVersion("PuertoBravo-0.9", "0.9"), new OlderVersion("PuertoBravo-2.0", "2.0") },
            game.OlderVersions);
        CollectionAssert.AreEqual(new[] { "PuertoBravo.exe", "Setup2.exe" }, game.CandidateExes);
        Assert.AreEqual("PuertoBravo.exe", game.Entries[0].ExeRelativePath, "The confirmed program is found again in the older folder.");
        Assert.AreEqual("Puerto Bravo: server", game.Entries[1].Name, "Extra entries are kept.");
        Assert.IsTrue(game.Confirmed);
        Assert.AreEqual("readme.txt", game.ReadmeRelativePath);
        CollectionAssert.AreEqual(new[] { "history.txt" }, game.OtherDocuments);
        CollectionAssert.AreEqual(new[] { "PuertoBravo-0.5" }, game.DismissedFolders, "Switching dismisses nothing.");
        Assert.AreEqual(GameStatus.Ok, game.Status);
    }

    [TestMethod]
    public void UseOlderVersion_ConfirmedProgramNotThere_FallsBackToBestGuessUnconfirmed()
    {
        Game game = Puerto();
        var editor = new GameDetailsEditor(game);

        editor.UseOlderVersion(game.OlderVersions[1], ["Old.exe", "OldEditor.exe"], []);
        editor.ApplyTo(game, Root, AllFoldersExist);

        Assert.AreEqual("PuertoBravo-0.9", game.FolderPath);
        Assert.AreEqual(new LaunchEntry("Puerto Bravo", "Old.exe"), game.Entries[0]);
        Assert.IsFalse(game.Confirmed);
        Assert.IsNull(game.ReadmeRelativePath);
        Assert.AreEqual(GameStatus.NeedsConfirmation, game.Status);
    }

    [TestMethod]
    public void UseOlderVersion_FolderGoneByOk_MarksTheGameMissing()
    {
        Game game = Puerto();
        var editor = new GameDetailsEditor(game);
        var checkedFolders = new List<string>();

        editor.UseOlderVersion(game.OlderVersions[0], ["PuertoBravo.exe"], []);
        editor.ApplyTo(game, Root, folder => { checkedFolders.Add(folder); return false; });

        Assert.AreEqual(GameStatus.Missing, game.Status);
        CollectionAssert.AreEqual(new[] { Path.Combine(Root, "PuertoBravo-1.0") }, checkedFolders);
    }

    [TestMethod]
    public void ApplyTo_WithoutFolderChange_DoesNotMarkAGameMissing()
    {
        Game game = Puerto();
        var editor = new GameDetailsEditor(game);
        editor.Draft.DisplayName = "Renamed";

        editor.ApplyTo(game, Root, _ => throw new AssertFailedException("A rename must not check folders."));

        Assert.AreEqual(GameStatus.Ok, game.Status);
    }

    [TestMethod]
    public void ApplyTo_MissingGameWithoutFolderChange_StaysMissing()
    {
        Game game = Puerto();
        game.Status = GameStatus.Missing;
        var editor = new GameDetailsEditor(game);
        editor.ChooseMainProgram("Editor.exe");

        editor.ApplyTo(game, Root, AllFoldersExist);

        Assert.AreEqual(GameStatus.Missing, game.Status, "Only a rescan or a folder switch decides that a missing game is back.");
    }

    [TestMethod]
    public void RemoveOlderVersion_DismissesItsFolderAndTakesItOffTheList()
    {
        Game game = Puerto();
        var editor = new GameDetailsEditor(game);

        editor.RemoveOlderVersion(game.OlderVersions[1]);
        editor.ApplyTo(game, Root, AllFoldersExist);

        CollectionAssert.AreEqual(new[] { new OlderVersion("PuertoBravo-1.0", "1.0") }, game.OlderVersions);
        CollectionAssert.AreEqual(new[] { "PuertoBravo-0.5", "PuertoBravo-0.9" }, game.DismissedFolders);
        Assert.AreEqual("PuertoBravo-2.0", game.FolderPath);
    }

    [TestMethod]
    public void RemoveOlderVersion_AlreadyDismissedFolder_IsNotAddedTwice()
    {
        Game game = Puerto();
        game.OlderVersions.Add(new OlderVersion("puertobravo-0.5", null));
        var editor = new GameDetailsEditor(game);

        editor.RemoveOlderVersion(game.OlderVersions[2]);

        CollectionAssert.AreEqual(new[] { "PuertoBravo-0.5" }, editor.Draft.DismissedFolders);
        Assert.HasCount(2, editor.Draft.OlderVersions);
    }

    [TestMethod]
    public void RemoveOlderVersion_NamingTheCurrentFolder_NeverDismissesIt()
    {
        // Damaged data: the current folder also listed as an older version.
        Game game = Puerto();
        game.OlderVersions.Add(new OlderVersion("puertobravo-2.0", "2.0"));
        var editor = new GameDetailsEditor(game);

        editor.RemoveOlderVersion(game.OlderVersions[2]);
        editor.ApplyTo(game, Root, AllFoldersExist);

        CollectionAssert.DoesNotContain(game.DismissedFolders, "puertobravo-2.0");
        CollectionAssert.DoesNotContain(game.DismissedFolders, "PuertoBravo-2.0");
        Assert.HasCount(2, game.OlderVersions);
        Assert.AreEqual("PuertoBravo-2.0", game.FolderPath);
    }

    [TestMethod]
    public void UseOlderVersion_ThenRemoveTheFormerCurrent_DismissesIt()
    {
        Game game = Puerto();
        var editor = new GameDetailsEditor(game);

        editor.UseOlderVersion(game.OlderVersions[0], ["PuertoBravo.exe"], []);
        editor.RemoveOlderVersion(editor.Draft.OlderVersions.Single(o => o.FolderPath == "PuertoBravo-2.0"));
        editor.ApplyTo(game, Root, AllFoldersExist);

        Assert.AreEqual("PuertoBravo-1.0", game.FolderPath);
        CollectionAssert.AreEqual(new[] { "PuertoBravo-0.5", "PuertoBravo-2.0" }, game.DismissedFolders);
        CollectionAssert.DoesNotContain(game.DismissedFolders, "PuertoBravo-1.0");
    }
}
