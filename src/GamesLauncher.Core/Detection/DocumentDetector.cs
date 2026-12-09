using System.Globalization;
using System.Text.RegularExpressions;

namespace GamesLauncher.Core.Detection;

public static partial class DocumentDetector
{
    /// <summary>Maximum number of folder levels below the game folder that are searched.</summary>
    public const int MaxDepth = 3;

    private static readonly string[] ExtensionOrder = [".html", ".htm", ".md", ".txt", ".chm", ".pdf"];

    private static readonly EnumerationOptions FlatOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
    };

    private sealed record Found(string RelativePath, int Depth, int LanguageGroup, int Strength, int ExtensionRank);

    /// <summary>Returns relative paths of readmes and manuals, best first. Empty when there are none.</summary>
    public static IReadOnlyList<string> Detect(string gameFolder, CultureInfo uiCulture)
    {
        var found = new List<Found>();
        Scan(gameFolder, string.Empty, 0, uiCulture.TwoLetterISOLanguageName.ToLowerInvariant(), found);

        return found
            .OrderBy(item => item.Depth)
            .ThenBy(item => item.LanguageGroup)
            .ThenBy(item => item.Strength)
            .ThenBy(item => item.ExtensionRank)
            .ThenBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Select(item => item.RelativePath)
            .ToList();
    }

    private static void Scan(string folder, string relativeFolder, int depth, string culture, List<Found> found)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*", FlatOptions))
        {
            int extensionRank = Array.IndexOf(ExtensionOrder, Path.GetExtension(file).ToLowerInvariant());
            if (extensionRank < 0)
            {
                continue;
            }

            string stem = Path.GetFileNameWithoutExtension(file);
            int strength = StrengthOf(stem);
            if (strength < 0)
            {
                continue;
            }

            found.Add(new Found(
                relativeFolder + Path.GetFileName(file),
                depth,
                LanguageGroupOf(stem, culture),
                strength,
                extensionRank));
        }

        if (depth >= MaxDepth)
        {
            return;
        }

        foreach (var subfolder in Directory.EnumerateDirectories(folder, "*", FlatOptions))
        {
            string childRelative = relativeFolder + Path.GetFileName(subfolder) + "\\";
            if (PathRules.IsInBundledFolder(childRelative + "x"))
            {
                continue;
            }

            Scan(subfolder, childRelative, depth + 1, culture, found);
        }
    }

    /// <summary>Lower is stronger; -1 means the name is not a document name.</summary>
    private static int StrengthOf(string stem)
    {
        string words = Separators().Replace(stem.ToLowerInvariant(), " ");
        if (words.Contains("readme", StringComparison.Ordinal) || words.Contains("read me", StringComparison.Ordinal))
        {
            return 0;
        }

        if (words.Contains("user manual", StringComparison.Ordinal))
        {
            return 2;
        }

        if (words.Contains("manual", StringComparison.Ordinal))
        {
            return 1;
        }

        if (words.Contains("guide", StringComparison.Ordinal))
        {
            return 3;
        }

        if (words.Contains("leeme", StringComparison.Ordinal) || words.Contains("lisezmoi", StringComparison.Ordinal))
        {
            return 4;
        }

        return -1;
    }

    /// <summary>0 = the UI language, 1 = English, 2 = untagged, 3 = another language.</summary>
    private static int LanguageGroupOf(string stem, string culture)
    {
        string? tag = LanguageOf(stem);
        if (tag is null)
        {
            return 2;
        }

        if (tag == culture)
        {
            return 0;
        }

        return tag == "en" ? 1 : 3;
    }

    private static string? LanguageOf(string stem)
    {
        var match = LanguageTag().Match(stem);
        if (match.Success)
        {
            string tag = match.Groups[1].Value.ToLowerInvariant();
            string before = stem[..match.Index];
            // "read_me" is a word, not the language "me".
            if (!(tag == "me" && before.Equals("read", StringComparison.OrdinalIgnoreCase)))
            {
                return tag;
            }
        }

        string lower = stem.ToLowerInvariant();
        if (lower.Contains("leeme", StringComparison.Ordinal))
        {
            return "es";
        }

        return lower.Contains("lisezmoi", StringComparison.Ordinal) ? "fr" : null;
    }

    [GeneratedRegex("[_-]([A-Za-z]{2})$")]
    private static partial Regex LanguageTag();

    [GeneratedRegex("[_.\\-]+")]
    private static partial Regex Separators();
}
