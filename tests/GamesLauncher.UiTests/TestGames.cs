namespace GamesLauncher.UiTests;

/// <summary>What a started copy of tests/TestGame recorded about its own start.</summary>
internal sealed record RecordedLaunch(string ExePath, string WorkingDirectory, string Arguments);

/// <summary>One start the app asked for while its test starter was on (GAMESLAUNCHER_TEST_STARTER_LOG); nothing was started.</summary>
internal sealed record LoggedStart(string FileName, string Arguments, string WorkingDirectory, bool UseShellExecute);

/// <summary>
/// A throwaway games folder whose game programs are real, runnable copies of tests/TestGame (a
/// windowless program that records how it was started and exits). Dispose deletes the folder.
/// Started only by the app under test, on the hidden desktop.
/// </summary>
internal sealed class TestGamesFolder : IDisposable
{
    /// <summary>The files a copy needs: the apphost finds TestGame.dll and its runtimeconfig beside itself, whatever its own name.</summary>
    private static readonly string[] Companions = ["TestGame.dll", "TestGame.runtimeconfig.json", "TestGame.deps.json"];

    private static readonly Lazy<string> TestGameExe =
        new(() => BuiltExe.Find(Path.Combine("tests", "TestGame"), "TestGame.exe"));

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "gl-play-" + Guid.NewGuid().ToString("N"));

    /// <summary>Places a copy of TestGame at this path relative to the root (with its companion files) and returns its full path.</summary>
    public string AddProgram(string relativePath)
    {
        string path = Path.Combine(Root, relativePath);
        string folder = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(folder);
        File.Copy(TestGameExe.Value, path);
        string source = Path.GetDirectoryName(TestGameExe.Value)!;
        foreach (string companion in Companions)
        {
            string target = Path.Combine(folder, companion);
            if (!File.Exists(target))
            {
                File.Copy(Path.Combine(source, companion), target);
            }
        }

        return path;
    }

    /// <summary>Creates a file with no content (and its folders) at this path relative to the root.</summary>
    public string AddEmptyFile(string relativePath)
    {
        string path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, []);
        return path;
    }

    public void Dispose()
    {
        // A started copy may still be exiting; try a few times.
        for (int attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                Directory.Delete(Root, recursive: true);
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200); // A leftover temp folder is harmless if this keeps failing.
            }
        }
    }
}
