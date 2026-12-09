using GamesLauncher.Core.Naming;

namespace GamesLauncher.Core.Detection;

public sealed record ExeCandidate(string RelativePath, int Score);

public sealed record ExeDetectionResult(IReadOnlyList<ExeCandidate> Ranked);

public static class ExeDetector
{
    /// <summary>Maximum number of folder levels below the game folder that are searched.</summary>
    public const int MaxDepth = 3;

    private static readonly EnumerationOptions FlatOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
    };

    public static ExeDetectionResult Detect(string gameFolder)
    {
        string folderKey = NameKeyOf(Path.GetFileName(gameFolder.TrimEnd('\\', '/')));
        var found = new List<(ExeCandidate Candidate, long Size)>();

        Scan(gameFolder, string.Empty, 0, folderKey, found);

        var ranked = found
            .OrderByDescending(item => item.Candidate.Score)
            .ThenByDescending(item => item.Size)
            .ThenBy(item => item.Candidate.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Select(item => item.Candidate)
            .ToList();

        return new ExeDetectionResult(ranked);
    }

    private static void Scan(
        string folder,
        string relativeFolder,
        int depth,
        string folderKey,
        List<(ExeCandidate Candidate, long Size)> found)
    {
        string parentName = depth == 0 ? Path.GetFileName(folder.TrimEnd('\\', '/')) : Path.GetFileName(folder);
        string parentKey = NameKeyOf(parentName);

        foreach (var file in Directory.EnumerateFiles(folder, "*.exe", FlatOptions))
        {
            string fileName = Path.GetFileName(file);
            if (PathRules.IsNonGameExeName(fileName))
            {
                continue;
            }

            string relativePath = relativeFolder + fileName;
            int score = 0;

            string exeKey = GameNameParser.ToNameKey(Path.GetFileNameWithoutExtension(fileName));
            if (Contains(exeKey, folderKey))
            {
                score += 100;
            }

            if (Contains(exeKey, parentKey))
            {
                score += 50;
            }

            score -= 10 * depth;
            if (HasDebugSegment(relativeFolder))
            {
                score -= 50;
            }

            found.Add((new ExeCandidate(relativePath, score), new FileInfo(file).Length));
        }

        if (depth >= MaxDepth)
        {
            return;
        }

        foreach (var subfolder in Directory.EnumerateDirectories(folder, "*", FlatOptions))
        {
            string name = Path.GetFileName(subfolder);
            string childRelative = relativeFolder + name + "\\";
            if (PathRules.IsInBundledFolder(childRelative + "x"))
            {
                continue;
            }

            Scan(subfolder, childRelative, depth + 1, folderKey, found);
        }
    }

    private static string NameKeyOf(string folderName) =>
        GameNameParser.ToNameKey(GameNameParser.Parse(folderName).DisplayName);

    private static bool Contains(string exeKey, string folderKey) =>
        exeKey.Length > 0 && folderKey.Length > 0
        && (exeKey.Contains(folderKey, StringComparison.Ordinal) || folderKey.Contains(exeKey, StringComparison.Ordinal));

    private static bool HasDebugSegment(string relativeFolder) =>
        relativeFolder.Split('\\', StringSplitOptions.RemoveEmptyEntries)
            .Any(segment => segment.Equals("debug", StringComparison.OrdinalIgnoreCase));
}
