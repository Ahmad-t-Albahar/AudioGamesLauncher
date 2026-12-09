using System.Globalization;
using GamesLauncher.Core.Detection;
using GamesLauncher.Core.Naming;

namespace GamesLauncher.Core.Scanning;

public sealed record DetectedGame(string FolderName, ParsedName Name, ExeDetectionResult Exes, IReadOnlyList<string> Documents);

public sealed record SkippedFolder(string FolderName, string Reason);

public sealed record ScanResult(IReadOnlyList<DetectedGame> Games, IReadOnlyList<SkippedFolder> Skipped);

public static class FolderScanner
{
    public const string ReasonNoProgram = "no game program found";
    public const string ReasonUnreadable = "could not be read";

    /// <summary>Scans the direct subfolders of <paramref name="gamesRoot"/>. Loose files are ignored.</summary>
    public static ScanResult Scan(string gamesRoot, CultureInfo uiCulture, CancellationToken ct = default)
    {
        var games = new List<DetectedGame>();
        var skipped = new List<SkippedFolder>();

        foreach (string folder in Directory.EnumerateDirectories(gamesRoot))
        {
            ct.ThrowIfCancellationRequested();
            string folderName = Path.GetFileName(folder);

            try
            {
                // The detectors skip inaccessible folders silently, including the root they are given,
                // so probe the candidate itself: listing it throws when access is denied.
                using (var probe = Directory.EnumerateFileSystemEntries(folder).GetEnumerator())
                {
                    probe.MoveNext();
                }

                var exes = ExeDetector.Detect(folder);
                if (exes.Ranked.Count == 0)
                {
                    skipped.Add(new SkippedFolder(folderName, ReasonNoProgram));
                    continue;
                }

                var documents = DocumentDetector.Detect(folder, uiCulture);
                games.Add(new DetectedGame(folderName, NameFor(folderName, exes), exes, documents));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PathTooLongException)
            {
                skipped.Add(new SkippedFolder(folderName, ReasonUnreadable));
            }
        }

        games.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.FolderName, b.FolderName));
        skipped.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.FolderName, b.FolderName));
        return new ScanResult(games, skipped);
    }

    private static ParsedName NameFor(string folderName, ExeDetectionResult exes)
    {
        var outer = GameNameParser.Parse(folderName);
        string? inner = SharedTopLevelFolder(exes);
        if (inner is null)
        {
            return outer;
        }

        var parsedInner = GameNameParser.Parse(inner);
        return parsedInner with { Version = parsedInner.Version ?? outer.Version };
    }

    /// <summary>The single top-level subfolder every ranked exe sits under, or null.</summary>
    private static string? SharedTopLevelFolder(ExeDetectionResult exes)
    {
        string? shared = null;
        foreach (var candidate in exes.Ranked)
        {
            int slash = candidate.RelativePath.IndexOf('\\');
            if (slash <= 0)
            {
                return null;
            }

            string first = candidate.RelativePath[..slash];
            if (shared is not null && !shared.Equals(first, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            shared = first;
        }

        return shared;
    }
}
