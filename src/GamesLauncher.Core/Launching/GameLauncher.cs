using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using GamesLauncher.Core.Model;

namespace GamesLauncher.Core.Launching;

public enum LaunchOutcome { Started, NotFound, Failed }

/// <param name="Outcome">What happened.</param>
/// <param name="Detail">The path not found, or Windows' own error text: for logs, never for speech.</param>
/// <param name="ErrorCode">For a failure Windows reported, its error code (for example 5, access denied); otherwise null.</param>
public sealed record LaunchResult(LaunchOutcome Outcome, string? Detail, int? ErrorCode = null);

public sealed partial class GameLauncher
{
    private const string Notepad = "notepad.exe";

    /// <summary>
    /// Document types handed to their own program (if one is registered). Anything else, including
    /// every kind of program or script, opens in Notepad, so "Open readme" can never run code.
    /// Markdown is listed but always opens in Notepad, which reads it best.
    /// </summary>
    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".htm", ".html", ".pdf", ".chm", ".rtf", ".doc", ".docx",
    };

    private readonly IProcessStarter _starter;
    private readonly TimeProvider _clock;
    private readonly Func<string, bool> _hasAssociation;

    public GameLauncher(IProcessStarter starter, TimeProvider clock)
        : this(starter, clock, HasRegisteredProgram)
    {
    }

    internal GameLauncher(IProcessStarter starter, TimeProvider clock, Func<string, bool> hasAssociation)
    {
        _starter = starter;
        _clock = clock;
        _hasAssociation = hasAssociation;
    }

    public LaunchResult Launch(Game game, LaunchEntry entry, string? gamesRoot)
    {
        if (game.ResolveFolder(gamesRoot) is not { } folder)
        {
            return new LaunchResult(LaunchOutcome.NotFound, game.FolderPath);
        }

        var exePath = Path.Combine(folder, entry.ExeRelativePath);
        if (!File.Exists(exePath))
        {
            return new LaunchResult(LaunchOutcome.NotFound, exePath);
        }

        string workingDirectory;
        if (string.IsNullOrEmpty(entry.WorkingFolderOverride))
        {
            workingDirectory = Path.GetDirectoryName(exePath) ?? folder;
        }
        else
        {
            workingDirectory = Path.IsPathRooted(entry.WorkingFolderOverride)
                ? entry.WorkingFolderOverride
                : Path.Combine(folder, entry.WorkingFolderOverride);
        }

        var info = new ProcessStartInfo
        {
            UseShellExecute = true,
            FileName = exePath,
            WorkingDirectory = workingDirectory,
            Arguments = entry.Arguments ?? "",
        };

        var result = TryStart(info, exePath);
        if (result.Outcome == LaunchOutcome.Started)
        {
            game.LastPlayed = _clock.GetUtcNow();
        }

        return result;
    }

    public LaunchResult OpenDocument(Game game, string relativePath, string? gamesRoot)
    {
        if (game.ResolveFolder(gamesRoot) is not { } folder)
        {
            return new LaunchResult(LaunchOutcome.NotFound, game.FolderPath);
        }

        var path = Path.Combine(folder, relativePath);
        if (!File.Exists(path))
        {
            return new LaunchResult(LaunchOutcome.NotFound, path);
        }

        var extension = Path.GetExtension(path);
        var useNotepad = !DocumentExtensions.Contains(extension)
            || string.Equals(extension, ".md", StringComparison.OrdinalIgnoreCase)
            || !_hasAssociation(extension);

        var info = useNotepad
            ? new ProcessStartInfo { UseShellExecute = true, FileName = Notepad, Arguments = "\"" + path + "\"" }
            : new ProcessStartInfo { UseShellExecute = true, FileName = path };

        return TryStart(info, path);
    }

    public LaunchResult OpenWebsite(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return new LaunchResult(LaunchOutcome.Failed, url);
        }

        return TryStart(new ProcessStartInfo { UseShellExecute = true, FileName = uri.AbsoluteUri }, url);
    }

    public LaunchResult OpenFolder(Game game, string? gamesRoot)
    {
        string? folder = game.ResolveFolder(gamesRoot);
        if (folder is null || !Directory.Exists(folder))
        {
            return new LaunchResult(LaunchOutcome.NotFound, folder ?? game.FolderPath);
        }

        return TryStart(new ProcessStartInfo { UseShellExecute = true, FileName = folder }, folder);
    }

    private LaunchResult TryStart(ProcessStartInfo info, string target)
    {
        try
        {
            _starter.Start(info);
            return new LaunchResult(LaunchOutcome.Started, target);
        }
        catch (Win32Exception ex)
        {
            // Detail is Windows' own text, for logs only; the app speaks plain words chosen by ErrorCode.
            return new LaunchResult(LaunchOutcome.Failed, ex.Message, ex.NativeErrorCode);
        }
    }

    internal static bool HasRegisteredProgram(string extension)
    {
        const uint NotTruncate = 0x20;
        const uint InitIgnoreUnknown = 0x400;
        const int CommandString = 1;

        var buffer = new char[2048];
        uint length = (uint)buffer.Length;
        var hr = AssocQueryStringW(NotTruncate | InitIgnoreUnknown, CommandString, extension, "open", ref buffer[0], ref length);
        return hr == 0 && length > 1;
    }

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int AssocQueryStringW(uint flags, int str, string assoc, string? extra, ref char output, ref uint outputLength);
}
