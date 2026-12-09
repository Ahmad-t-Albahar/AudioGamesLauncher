namespace GamesLauncher.Core.Tests.Fixtures;

/// <summary>
/// A throwaway folder tree under the temp folder. Dispose deletes it.
/// Relative paths accept both '/' and '\' separators.
/// </summary>
public sealed class FixtureTree : IDisposable
{
    public FixtureTree()
    {
        Root = Path.Combine(Path.GetTempPath(), "GamesLauncherTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    /// <summary>Creates a tree containing each file as a zero-byte file.</summary>
    public static FixtureTree Create(params string[] relativeFiles)
    {
        var tree = new FixtureTree();
        foreach (var file in relativeFiles)
        {
            tree.AddFile(file);
        }

        return tree;
    }

    /// <summary>Adds a file of exactly <paramref name="sizeBytes"/> zero bytes, replacing any existing file.</summary>
    public void AddFile(string relativePath, int sizeBytes = 0)
    {
        var normalized = relativePath.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.Combine(Root, normalized);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        using var stream = new FileStream(fullPath, FileMode.Create, FileAccess.Write);
        stream.SetLength(sizeBytes);
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
