namespace GamesLauncher.Core.Detection;

public static class PathRules
{
    private static readonly HashSet<string> BundledFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "python", "portablegit", "git", "lib", "site-packages", "node_modules",
        "redist", "_commonredist", "directx",
    };

    private static readonly string[] NonGameWords =
    [
        "setup", "install", "unins", "update", "crashhandler", "crashreport",
        "crashpad", "redist", "dxsetup", "dotnetfx",
    ];

    /// <summary>True when any folder segment of the relative path (the file name excluded) is a bundled-tool folder.</summary>
    public static bool IsInBundledFolder(string relativePath)
    {
        var segments = relativePath.Split('\\', '/');
        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (BundledFolders.Contains(segments[i]))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsNonGameExeName(string fileName)
    {
        foreach (var word in NonGameWords)
        {
            if (fileName.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
