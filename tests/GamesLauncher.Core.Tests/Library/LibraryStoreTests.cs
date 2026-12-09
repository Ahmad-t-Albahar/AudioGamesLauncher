using GamesLauncher.Core.Model;

namespace GamesLauncher.Core.Tests.Storage;

[TestClass]
public class LibraryStoreTests
{
    private string _dir = "";

    [TestInitialize]
    public void Init()
    {
        _dir = Path.Combine(Path.GetTempPath(), "gl-store-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static Game SampleGame() => new()
    {
        Id = Guid.NewGuid(),
        DisplayName = "Puerto Bravo",
        NameKey = "puerto bravo",
        FolderPath = "PuertoBravo_v1.8.3",
        AddedByHand = true,
        Entries = [new LaunchEntry("Play", "PuertoBravo.exe", "-fast", "bin")],
        CandidateExes = ["PuertoBravo.exe", "Setup.exe"],
        ReadmeRelativePath = "readme.txt",
        OtherDocuments = ["manual.pdf"],
        Website = "https://example.com",
        Notes = "note",
        DetectedVersion = "1.8.3",
        Confirmed = true,
        Status = GameStatus.NeedsConfirmation,
        LastPlayed = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero),
        OlderVersions = [new OlderVersion(@"old\PB_1.0", "1.0")],
        DismissedFolders = ["PB_0.9"],
    };

    [TestMethod]
    public void SaveThenLoad_RoundTripsAllFields()
    {
        var store = new LibraryStore(_dir);
        store.LoadLibrary();
        var game = SampleGame();
        store.SaveLibrary(new Library { GamesRoot = @"D:\Games", Games = [game] });

        var result = new LibraryStore(_dir).LoadLibrary();

        Assert.IsNull(result.Problem);
        Assert.AreEqual(@"D:\Games", result.Value.GamesRoot);
        Assert.AreEqual(1, result.Value.SchemaVersion);
        var g = result.Value.Games.Single();
        Assert.AreEqual(game.Id, g.Id);
        Assert.AreEqual(game.DisplayName, g.DisplayName);
        Assert.AreEqual(game.NameKey, g.NameKey);
        Assert.AreEqual(game.FolderPath, g.FolderPath);
        Assert.IsTrue(g.AddedByHand);
        Assert.AreEqual(new LaunchEntry("Play", "PuertoBravo.exe", "-fast", "bin"), g.Entries[0]);
        CollectionAssert.AreEqual(game.CandidateExes, g.CandidateExes);
        Assert.AreEqual("readme.txt", g.ReadmeRelativePath);
        CollectionAssert.AreEqual(game.OtherDocuments, g.OtherDocuments);
        Assert.AreEqual("https://example.com", g.Website);
        Assert.AreEqual("note", g.Notes);
        Assert.AreEqual("1.8.3", g.DetectedVersion);
        Assert.IsTrue(g.Confirmed);
        Assert.AreEqual(GameStatus.NeedsConfirmation, g.Status);
        Assert.AreEqual(game.LastPlayed, g.LastPlayed);
        Assert.AreEqual(new OlderVersion(@"old\PB_1.0", "1.0"), g.OlderVersions[0]);
        CollectionAssert.AreEqual(new[] { "PB_0.9" }, g.DismissedFolders);

        var text = File.ReadAllText(Path.Combine(_dir, "library.json"));
        StringAssert.Contains(text, "\"displayName\"");
        StringAssert.Contains(text, "\"NeedsConfirmation\"");
    }

    [TestMethod]
    public void Load_NoFile_ReturnsEmptyLibraryNoProblem()
    {
        var result = new LibraryStore(_dir).LoadLibrary();
        Assert.IsNull(result.Problem);
        Assert.AreEqual(0, result.Value.Games.Count);
    }

    [TestMethod]
    public void Load_CorruptFile_ReturnsEmptyAndKeepsBackup()
    {
        File.WriteAllText(Path.Combine(_dir, "library.json"), "{not json");
        var result = new LibraryStore(_dir).LoadLibrary();

        Assert.AreEqual(0, result.Value.Games.Count);
        Assert.IsNotNull(result.Problem);
        Assert.AreEqual("{not json", File.ReadAllText(Path.Combine(_dir, "library.json.bad")));
    }

    [TestMethod]
    public void Load_CorruptFile_ProblemIsPlainLanguage()
    {
        File.WriteAllText(Path.Combine(_dir, "library.json"), "{not json");
        var result = new LibraryStore(_dir).LoadLibrary();

        // Spoken by the screen reader, so no parser detail.
        Assert.AreEqual(
            "library.json could not be read, so the list starts empty. A copy was kept as library.json.bad.",
            result.Problem);
    }

    [TestMethod]
    public void Load_LockedFile_ReturnsEmptyWithProblemAndBlocksSave()
    {
        var path = Path.Combine(_dir, "library.json");
        var store = new LibraryStore(_dir);
        store.LoadLibrary();
        store.SaveLibrary(new Library { Games = [SampleGame()] });
        string original = File.ReadAllText(path);

        LoadResult<Library> result;
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            result = store.LoadLibrary();
        }

        Assert.AreEqual(0, result.Value.Games.Count, "An unreadable library should load as empty.");
        Assert.AreEqual(
            "library.json could not be opened, so the list starts empty. It was left untouched and will not be overwritten.",
            result.Problem);
        Assert.ThrowsExactly<InvalidOperationException>(
            () => store.SaveLibrary(new Library()), "Saving must be blocked after the library could not be read.");
        Assert.AreEqual(original, File.ReadAllText(path), "The unreadable library must be left as it was.");
    }

    [TestMethod]
    public void Load_CorruptFile_BackupFails_ReturnsProblemAndBlocksSave()
    {
        var path = Path.Combine(_dir, "library.json");
        File.WriteAllText(path, "{not json");
        Directory.CreateDirectory(Path.Combine(_dir, "library.json.bad")); // File.Copy onto a folder fails.
        var store = new LibraryStore(_dir);

        var result = store.LoadLibrary();

        Assert.AreEqual(0, result.Value.Games.Count);
        Assert.AreEqual(
            "library.json could not be read, so the list starts empty. No copy could be kept, so it was left untouched and will not be overwritten.",
            result.Problem);
        Assert.ThrowsExactly<InvalidOperationException>(
            () => store.SaveLibrary(new Library()), "Saving must be blocked when no backup could be kept.");
        Assert.AreEqual("{not json", File.ReadAllText(path));
    }

    [TestMethod]
    public void Load_AfterBlockedLoad_ReadableFileUnblocksSave()
    {
        var path = Path.Combine(_dir, "library.json");
        var store = new LibraryStore(_dir);
        store.LoadLibrary();
        store.SaveLibrary(new Library());
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            store.LoadLibrary();
        }

        Assert.IsNull(store.LoadLibrary().Problem);
        store.SaveLibrary(new Library { Games = [SampleGame()] });
        Assert.AreEqual(1, store.LoadLibrary().Value.Games.Count);
    }

    [TestMethod]
    public void Load_CorruptFile_KeepsPreviousBackup_AndUsesADatedName()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 9, 14, 5, 6, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 9))));
        File.WriteAllText(Path.Combine(_dir, "library.json.bad"), "old");
        File.WriteAllText(Path.Combine(_dir, "library.json"), "{nope");

        var result = new LibraryStore(_dir, clock).LoadLibrary();

        Assert.AreEqual("old", File.ReadAllText(Path.Combine(_dir, "library.json.bad")), "An earlier backup must never be overwritten.");
        Assert.AreEqual("{nope", File.ReadAllText(Path.Combine(_dir, "library.json.20261209-140506.bad")));
        Assert.AreEqual(
            "library.json could not be read, so the list starts empty. A copy was kept as library.json.20261209-140506.bad.",
            result.Problem);
    }

    [TestMethod]
    public void Load_CorruptFile_DatedBackupTaken_AddsANumber()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 9, 14, 5, 6, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 9))));
        File.WriteAllText(Path.Combine(_dir, "settings.json.bad"), "first");
        File.WriteAllText(Path.Combine(_dir, "settings.json.20261209-140506.bad"), "second");
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "[[[");
        var store = new LibraryStore(_dir, clock);

        var result = store.LoadSettings();

        Assert.AreEqual("first", File.ReadAllText(Path.Combine(_dir, "settings.json.bad")));
        Assert.AreEqual("second", File.ReadAllText(Path.Combine(_dir, "settings.json.20261209-140506.bad")));
        Assert.AreEqual("[[[", File.ReadAllText(Path.Combine(_dir, "settings.json.20261209-140506-2.bad")));
        StringAssert.EndsWith(result.Problem, "A copy was kept as settings.json.20261209-140506-2.bad.");
        store.SaveSettings(new Settings()); // A kept copy unblocks saving.
    }

    [TestMethod]
    public void Save_KeepsThePreviousFileAsBak_AndLeavesNoTempFile()
    {
        var store = new LibraryStore(_dir);
        store.LoadLibrary();
        store.SaveLibrary(new Library { GamesRoot = @"D:\First" });
        store.SaveLibrary(new Library { GamesRoot = @"D:\Second" });

        Assert.AreEqual(@"D:\Second", new LibraryStore(_dir).LoadLibrary().Value.GamesRoot);
        StringAssert.Contains(File.ReadAllText(Path.Combine(_dir, "library.json.bak")), @"D:\\First");
        CollectionAssert.AreEquivalent(
            new[] { "library.json", "library.json.bak" },
            Directory.GetFiles(_dir).Select(Path.GetFileName).ToArray());
    }

    [TestMethod]
    public void Save_Settings_KeepsThePreviousFileAsBak()
    {
        var store = new LibraryStore(_dir);
        store.LoadSettings();
        store.SaveSettings(new Settings { ScanOnOpen = false });
        store.SaveSettings(new Settings { ScanOnOpen = true });

        Assert.IsTrue(new LibraryStore(_dir).LoadSettings().Value.ScanOnOpen);
        StringAssert.Contains(File.ReadAllText(Path.Combine(_dir, "settings.json.bak")), "\"scanOnOpen\": false");
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Local;
    }

    [TestMethod]
    public void Load_NewerSchemaVersion_ReturnsProblemAndDoesNotOverwrite()
    {
        var path = Path.Combine(_dir, "library.json");
        const string original = "{\"schemaVersion\": 2, \"games\": []}";
        File.WriteAllText(path, original);
        var store = new LibraryStore(_dir);

        var result = store.LoadLibrary();

        Assert.IsNotNull(result.Problem);
        Assert.AreEqual(0, result.Value.Games.Count);
        Assert.ThrowsExactly<InvalidOperationException>(() => store.SaveLibrary(new Library()));
        Assert.AreEqual(original, File.ReadAllText(path));
    }

    [TestMethod]
    public void Save_IsAtomic_NoTempFileLeft()
    {
        var store = new LibraryStore(_dir);
        store.LoadLibrary();
        store.SaveLibrary(new Library());
        var files = Directory.GetFiles(_dir).Select(Path.GetFileName).ToArray();
        CollectionAssert.AreEqual(new[] { "library.json" }, files);
    }

    [TestMethod]
    public void Settings_RoundTripAndDefaults()
    {
        var store = new LibraryStore(_dir);
        var defaults = store.LoadSettings();
        Assert.IsNull(defaults.Problem);
        Assert.IsTrue(defaults.Value.ScanOnOpen);
        Assert.IsFalse(defaults.Value.MinimizeAfterLaunch);

        store.SaveSettings(new Settings { ScanOnOpen = false, MinimizeAfterLaunch = true });
        var loaded = store.LoadSettings().Value;
        Assert.IsFalse(loaded.ScanOnOpen);
        Assert.IsTrue(loaded.MinimizeAfterLaunch);
    }

    [TestMethod]
    public void Settings_Corrupt_KeepsBackupAndReturnsDefaults()
    {
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "[[[");
        var result = new LibraryStore(_dir).LoadSettings();
        Assert.IsNotNull(result.Problem);
        Assert.IsTrue(result.Value.ScanOnOpen);
        Assert.AreEqual("[[[", File.ReadAllText(Path.Combine(_dir, "settings.json.bad")));
    }

    [TestMethod]
    public void Settings_Corrupt_ProblemIsPlainLanguage()
    {
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "[[[");
        var result = new LibraryStore(_dir).LoadSettings();
        Assert.AreEqual(
            "settings.json could not be read, so default settings are used. A copy was kept as settings.json.bad.",
            result.Problem);
    }

    [TestMethod]
    public void Settings_LockedFile_ReturnsDefaultsWithProblem()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{\"scanOnOpen\": false}");

        LoadResult<Settings> result;
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            result = new LibraryStore(_dir).LoadSettings();
        }

        Assert.IsTrue(result.Value.ScanOnOpen, "Unreadable settings should give the defaults.");
        Assert.AreEqual(
            "settings.json could not be opened, so default settings are used. It was left untouched and will not be overwritten.",
            result.Problem);
    }

    [TestMethod]
    public void Settings_Corrupt_BackupFails_ReturnsDefaultsWithProblem()
    {
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "[[[");
        Directory.CreateDirectory(Path.Combine(_dir, "settings.json.bad"));

        var result = new LibraryStore(_dir).LoadSettings();

        Assert.IsTrue(result.Value.ScanOnOpen);
        Assert.AreEqual(
            "settings.json could not be read, so default settings are used. No copy could be kept, so it was left untouched and will not be overwritten.",
            result.Problem);
    }

    [TestMethod]
    public void ResolveFolder_RelativeAndAbsolute()
    {
        var rel = new Game { FolderPath = "Foo_1.0" };
        var abs = new Game { FolderPath = @"E:\Other\Bar" };
        Assert.AreEqual(@"D:\Games\Foo_1.0", rel.ResolveFolder(@"D:\Games"));
        Assert.AreEqual(@"E:\Other\Bar", abs.ResolveFolder(@"D:\Games"));
        Assert.AreEqual(@"E:\Other\Bar", abs.ResolveFolder(null));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void ResolveFolder_RelativeWithoutRoot_IsNull(string? gamesRoot)
    {
        // Never resolved against the working directory: with no games folder, a relative folder is missing.
        Assert.IsNull(new Game { FolderPath = "Foo_1.0" }.ResolveFolder(gamesRoot));
        Assert.IsNull(GameFolders.Resolve("Foo_1.0", gamesRoot));
        Assert.AreEqual(@"E:\Other\Bar", GameFolders.Resolve(@"E:\Other\Bar", gamesRoot));
        Assert.AreEqual(@"D:\Games\Foo_1.0", GameFolders.Resolve("Foo_1.0", @"D:\Games"));
    }

    [TestMethod]
    public void DataPaths_UsesEnvironmentOverrideAndCreatesFolder()
    {
        var old = Environment.GetEnvironmentVariable("GAMESLAUNCHER_DATA_DIR");
        var target = Path.Combine(_dir, "sub", "data");
        try
        {
            Environment.SetEnvironmentVariable("GAMESLAUNCHER_DATA_DIR", target);
            Assert.AreEqual(target, DataPaths.Resolve());
            Assert.IsTrue(Directory.Exists(target));
        }
        finally
        {
            Environment.SetEnvironmentVariable("GAMESLAUNCHER_DATA_DIR", old);
        }
    }

    [TestMethod]
    public void DataPaths_Locate_DoesNotCreateTheFolder()
    {
        var old = Environment.GetEnvironmentVariable("GAMESLAUNCHER_DATA_DIR");
        var target = Path.Combine(_dir, "not", "yet");
        try
        {
            Environment.SetEnvironmentVariable("GAMESLAUNCHER_DATA_DIR", target);
            Assert.AreEqual(target, DataPaths.Locate());
            Assert.IsFalse(Directory.Exists(target), "Locate only names the folder; the app creates it and reports a failure.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("GAMESLAUNCHER_DATA_DIR", old);
        }
    }

    [TestMethod]
    public void Load_NullGames_BecomesEmptyList()
    {
        File.WriteAllText(Path.Combine(_dir, "library.json"), "{\"schemaVersion\":1,\"games\":null}");
        var result = new LibraryStore(_dir).LoadLibrary();
        Assert.IsNull(result.Problem);
        Assert.IsNotNull(result.Value.Games);
        Assert.AreEqual(0, result.Value.Games.Count);
    }

    [TestMethod]
    public void Load_NullListsAndNullElements_AreNormalized()
    {
        File.WriteAllText(Path.Combine(_dir, "library.json"), """
            {"games":[null,
              {"displayName":"A","entries":null,"candidateExes":null,"otherDocuments":null,"olderVersions":null,"dismissedFolders":null},
              {"displayName":"B","candidateExes":[null,"x.exe"],"olderVersions":[null],"dismissedFolders":[null,"old"],
               "entries":[null,{"name":"Play","exeRelativePath":"p.exe"},{"name":null,"exeRelativePath":"sub\\q.exe"},{"name":"Bad","exeRelativePath":null}]}]}
            """);
        var result = new LibraryStore(_dir).LoadLibrary();

        Assert.IsNull(result.Problem);
        Assert.AreEqual(2, result.Value.Games.Count);
        var a = result.Value.Games[0];
        Assert.AreEqual(0, a.Entries.Count);
        Assert.AreEqual(0, a.CandidateExes.Count);
        Assert.AreEqual(0, a.OtherDocuments.Count);
        Assert.AreEqual(0, a.OlderVersions.Count);
        Assert.AreEqual(0, a.DismissedFolders.Count);
        var b = result.Value.Games[1];
        CollectionAssert.AreEqual(new[] { "x.exe" }, b.CandidateExes);
        Assert.AreEqual(0, b.OlderVersions.Count);
        CollectionAssert.AreEqual(new[] { "old" }, b.DismissedFolders);
        Assert.AreEqual(2, b.Entries.Count);
        Assert.AreEqual("Play", b.Entries[0].Name);
        Assert.AreEqual("q.exe", b.Entries[1].Name);
    }

    [TestMethod]
    public void Load_CorruptAfterNewerSchema_UnblocksSave()
    {
        var path = Path.Combine(_dir, "library.json");
        var store = new LibraryStore(_dir);
        File.WriteAllText(path, "{\"schemaVersion\":2}");
        store.LoadLibrary();
        File.WriteAllText(path, "{bad");
        store.LoadLibrary();
        store.SaveLibrary(new Library());
        Assert.AreEqual(1, new LibraryStore(_dir).LoadLibrary().Value.SchemaVersion);
    }

    [TestMethod]
    public void SaveLibrary_WithoutLoad_ThrowsAndLeavesFile()
    {
        var path = Path.Combine(_dir, "library.json");
        File.WriteAllText(path, "{\"games\":[{\"displayName\":\"Keep me\"}]}");

        Assert.ThrowsExactly<InvalidOperationException>(
            () => new LibraryStore(_dir).SaveLibrary(new Library()),
            "Saving before loading would overwrite the library blindly.");
        Assert.AreEqual("{\"games\":[{\"displayName\":\"Keep me\"}]}", File.ReadAllText(path));
    }

    [TestMethod]
    public void SaveSettings_WithoutLoad_ThrowsAndLeavesFile()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{\"scanOnOpen\": false}");

        Assert.ThrowsExactly<InvalidOperationException>(
            () => new LibraryStore(_dir).SaveSettings(new Settings()),
            "Saving before loading would overwrite the settings blindly.");
        Assert.AreEqual("{\"scanOnOpen\": false}", File.ReadAllText(path));
    }

    [TestMethod]
    public void Settings_LockedFile_BlocksSave()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{\"scanOnOpen\": false}");
        var store = new LibraryStore(_dir);

        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            store.LoadSettings();
        }

        Assert.ThrowsExactly<InvalidOperationException>(
            () => store.SaveSettings(new Settings()), "Saving must be blocked after the settings could not be read.");
        Assert.AreEqual("{\"scanOnOpen\": false}", File.ReadAllText(path));
    }

    [TestMethod]
    public void Settings_Corrupt_BackupFails_BlocksSave()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "[[[");
        Directory.CreateDirectory(Path.Combine(_dir, "settings.json.bad"));
        var store = new LibraryStore(_dir);

        store.LoadSettings();

        Assert.ThrowsExactly<InvalidOperationException>(
            () => store.SaveSettings(new Settings()), "Saving must be blocked when no backup could be kept.");
        Assert.AreEqual("[[[", File.ReadAllText(path));
    }

    [TestMethod]
    public void Settings_Corrupt_WithBackup_AllowsSave()
    {
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "[[[");
        var store = new LibraryStore(_dir);
        store.LoadSettings();

        store.SaveSettings(new Settings { ScanOnOpen = false });

        Assert.IsFalse(new LibraryStore(_dir).LoadSettings().Value.ScanOnOpen);
        Assert.AreEqual("[[[", File.ReadAllText(Path.Combine(_dir, "settings.json.bad")));
    }

    [TestMethod]
    public void Settings_AfterBlockedLoad_ReadableFileUnblocksSave()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{\"scanOnOpen\": false}");
        var store = new LibraryStore(_dir);
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            store.LoadSettings();
        }

        Assert.IsNull(store.LoadSettings().Problem);
        store.SaveSettings(new Settings { MinimizeAfterLaunch = true });
        Assert.IsTrue(store.LoadSettings().Value.MinimizeAfterLaunch);
    }

    private static Exception MakeError(string kind) => kind switch
    {
        "NotSupported" => new NotSupportedException("unsupported shape"),
        "InvalidOperation" => new InvalidOperationException("bad shape"),
        "Argument" => new ArgumentException("bad argument"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [TestMethod]
    [DataRow("NotSupported")]
    [DataRow("InvalidOperation")]
    [DataRow("Argument")]
    public void Load_NonJsonDeserializeError_TreatedAsCorruptLibrary(string kind)
    {
        File.WriteAllText(Path.Combine(_dir, "library.json"), "{\"games\":[]}");
        var store = new LibraryStore(_dir, (_, _) => throw MakeError(kind));

        var result = store.LoadLibrary();

        Assert.AreEqual(0, result.Value.Games.Count);
        Assert.AreEqual(
            "library.json could not be read, so the list starts empty. A copy was kept as library.json.bad.",
            result.Problem);
        Assert.AreEqual("{\"games\":[]}", File.ReadAllText(Path.Combine(_dir, "library.json.bad")));
    }

    [TestMethod]
    [DataRow("NotSupported")]
    [DataRow("InvalidOperation")]
    [DataRow("Argument")]
    public void Load_NonJsonDeserializeError_TreatedAsCorruptSettings(string kind)
    {
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{\"scanOnOpen\": false}");
        var store = new LibraryStore(_dir, (_, _) => throw MakeError(kind));

        var result = store.LoadSettings();

        Assert.IsTrue(result.Value.ScanOnOpen, "Defaults are used when the settings cannot be read.");
        Assert.AreEqual(
            "settings.json could not be read, so default settings are used. A copy was kept as settings.json.bad.",
            result.Problem);
        Assert.AreEqual("{\"scanOnOpen\": false}", File.ReadAllText(Path.Combine(_dir, "settings.json.bad")));
    }

    [TestMethod]
    [DataRow("library.json")]
    [DataRow("settings.json")]
    public void Load_FileHiddenByPermissions_BlocksSave(string fileName)
    {
        // A file this user may neither list nor read: File.Exists says false, yet the file is there.
        var path = Path.Combine(_dir, fileName);
        File.WriteAllText(path, "{}");
        var store = new LibraryStore(_dir);
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var fileRule = new System.Security.AccessControl.FileSystemAccessRule(user,
            System.Security.AccessControl.FileSystemRights.ReadData | System.Security.AccessControl.FileSystemRights.ReadAttributes,
            System.Security.AccessControl.AccessControlType.Deny);
        var dirRule = new System.Security.AccessControl.FileSystemAccessRule(user,
            System.Security.AccessControl.FileSystemRights.ListDirectory,
            System.Security.AccessControl.AccessControlType.Deny);
        var file = new FileInfo(path);
        var dir = new DirectoryInfo(_dir);
        var fileAcl = file.GetAccessControl();
        fileAcl.AddAccessRule(fileRule);
        file.SetAccessControl(fileAcl);
        var dirAcl = dir.GetAccessControl();
        dirAcl.AddAccessRule(dirRule);
        dir.SetAccessControl(dirAcl);
        try
        {
            if (File.Exists(path)) Assert.Inconclusive("This account can still see the file, so the case cannot be set up.");

            string? problem = fileName == "library.json" ? store.LoadLibrary().Problem : store.LoadSettings().Problem;

            Assert.IsNotNull(problem, "A file that exists but cannot be seen must be reported, not treated as missing.");
            Assert.ThrowsExactly<InvalidOperationException>(() =>
            {
                if (fileName == "library.json") store.SaveLibrary(new Library());
                else store.SaveSettings(new Settings());
            });
        }
        finally
        {
            dirAcl = dir.GetAccessControl();
            dirAcl.RemoveAccessRuleSpecific(dirRule);
            dir.SetAccessControl(dirAcl);
            fileAcl = file.GetAccessControl();
            fileAcl.RemoveAccessRuleSpecific(fileRule);
            file.SetAccessControl(fileAcl);
        }
        Assert.AreEqual("{}", File.ReadAllText(path), "The hidden file must be left as it was.");
    }
}
