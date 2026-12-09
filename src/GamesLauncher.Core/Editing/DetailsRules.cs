namespace GamesLauncher.Core.Editing;

/// <summary>Checks for what the user types or picks in Edit details.</summary>
public static class DetailsRules
{
    /// <summary>
    /// True when <paramref name="text"/> is empty (no website: <paramref name="website"/> is null) or an
    /// absolute http or https address with a host (<paramref name="website"/> is the text, trimmed).
    /// Anything else, such as a bare domain or another scheme, is refused.
    /// </summary>
    public static bool TryNormalizeWebsite(string text, out string? website)
    {
        website = null;
        string trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return true;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host))
        {
            return false;
        }

        website = trimmed;
        return true;
    }

    /// <summary>
    /// True when the chosen file is inside the game's folder; <paramref name="relativePath"/> is then its
    /// path relative to that folder, as entries and documents are stored. A file anywhere else (another
    /// folder, another drive, or the game folder itself) is refused.
    /// </summary>
    public static bool TryMakeRelative(string gameFolder, string chosenPath, out string? relativePath)
    {
        relativePath = null;
        string relative = Path.GetRelativePath(gameFolder, chosenPath);
        if (relative == "." || Path.IsPathRooted(relative)
            || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return false;
        }

        relativePath = relative;
        return true;
    }
}
