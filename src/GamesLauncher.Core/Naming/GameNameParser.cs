using System.Text;
using System.Text.RegularExpressions;

namespace GamesLauncher.Core.Naming;

public sealed record ParsedName(string DisplayName, string? Version, string NameKey);

public static class GameNameParser
{
    private static readonly Regex VersionPattern = new(
        @"(?<=^|[-_. ])v?(\d+(?:\.\d+)+(?:-\d+)?)(?=$|[-_. ])",
        RegexOptions.CultureInvariant);

    private static readonly char[] Separators = ['-', '_', '.', ' '];

    private static readonly HashSet<string> PlatformTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "windows", "win", "win32", "win64", "x64", "x86", "amd64", "portable",
    };

    public static ParsedName Parse(string folderName)
    {
        string remainder = folderName;
        string? version = null;

        var matches = VersionPattern.Matches(folderName);
        if (matches.Count > 0)
        {
            var last = matches[^1];
            version = last.Groups[1].Value;
            remainder = folderName.Remove(last.Index, last.Length).Insert(last.Index, " ");
        }

        var tokens = remainder
            .Split(Separators, StringSplitOptions.RemoveEmptyEntries)
            .Where(token => !PlatformTags.Contains(token));

        string display = string.Join(' ', tokens);
        if (display.Length == 0)
        {
            display = folderName.Trim();
        }

        return new ParsedName(display, version, ToNameKey(display));
    }

    public static string ToNameKey(string displayName)
    {
        var key = new StringBuilder(displayName.Length);
        foreach (char c in displayName)
        {
            if (char.IsLetterOrDigit(c))
            {
                key.Append(char.ToLowerInvariant(c));
            }
        }

        return key.ToString();
    }
}
