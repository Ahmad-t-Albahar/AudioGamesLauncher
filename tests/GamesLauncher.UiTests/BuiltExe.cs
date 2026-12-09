namespace GamesLauncher.UiTests;

/// <summary>
/// Finds an exe that this test project builds first through a ProjectReference with
/// ReferenceOutputAssembly="false". It sits at &lt;project folder&gt;/bin/&lt;Configuration&gt;/&lt;TargetFramework&gt;/,
/// in the same configuration and framework as this test assembly.
/// </summary>
internal static class BuiltExe
{
    /// <param name="projectFolder">The project folder relative to the repository root, for example "src/GamesLauncher.App".</param>
    /// <param name="exeName">The exe file name, for example "GamesLauncher.App.exe".</param>
    public static string Find(string projectFolder, string exeName)
    {
        var outputDir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        string framework = outputDir.Name;
        string configuration = outputDir.Parent!.Name;

        string exe = Path.Combine(RepoRoot(), projectFolder, "bin", configuration, framework, exeName);
        if (!File.Exists(exe))
        {
            throw new FileNotFoundException($"{exeName} was not built.", exe);
        }

        return exe;
    }

    /// <summary>The repository root: the first folder above the test output that holds GamesLauncher.slnx.</summary>
    public static string RepoRoot()
    {
        var outputDir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        DirectoryInfo? root = outputDir;
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "GamesLauncher.slnx")))
        {
            root = root.Parent;
        }

        return root?.FullName ?? throw new InvalidOperationException($"Repository root not found above {outputDir.FullName}.");
    }
}
