using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace GamesLauncher.Core.Scanning;

/// <summary>
/// Compares folder paths that may be written in different forms: a short (8.3) name such as
/// <c>C:\Users\USERNA~1</c> and its long name, a folder reached through a junction or symbolic link
/// and the folder it points to, either case, '/' or '\', with or without a trailing separator. The
/// standard Open dialog gives long names, while a stored games folder may be short. Only reads from
/// the file system (a handle opened with no access rights, to ask for the final path); never changes
/// anything.
/// </summary>
public static class FolderPaths
{
    private const int MaxLongPath = 32767;

    /// <summary>
    /// The full path as Windows finally resolves it where the path exists (long names, junctions and
    /// links followed: GetFinalPathNameByHandle), else with long names (GetLongPathName), else only
    /// made full; never with a trailing separator (a drive keeps its own).
    /// </summary>
    public static string Canonical(string path)
    {
        string full = Path.GetFullPath(path);
        string result = FinalPath(full) ?? LongPath(full) ?? full;
        return Path.TrimEndingDirectorySeparator(result);
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="folder"/> or lies inside it (see <see cref="Canonical"/>).</summary>
    public static bool IsSameOrInside(string path, string folder) => IsSameOrInsideCanonical(Canonical(path), Canonical(folder));

    /// <summary><see cref="IsSameOrInside"/> for two paths already made <see cref="Canonical"/>; compares text only.</summary>
    internal static bool IsSameOrInsideCanonical(string inner, string outer)
    {
        if (string.Equals(inner, outer, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string prefix = Path.EndsInDirectorySeparator(outer) ? outer : outer + Path.DirectorySeparatorChar;
        return inner.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The final path of an existing file or folder in DOS form (no \\?\ prefix), or null.</summary>
    private static string? FinalPath(string full)
    {
        // No access rights are asked for: the handle only names the object. Backup semantics lets
        // it open a folder.
        using SafeFileHandle handle = CreateFileW(
            full, 0, FileShareAll, IntPtr.Zero, OpenExisting, FileFlagBackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return null;
        }

        var buffer = new StringBuilder(260);
        uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
        if (length >= buffer.Capacity && length <= MaxLongPath)
        {
            buffer = new StringBuilder((int)length + 1);
            length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
        }

        if (length == 0 || length >= buffer.Capacity)
        {
            return null;
        }

        string final = buffer.ToString();
        if (final.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            return @"\\" + final[8..];
        }

        return final.StartsWith(@"\\?\", StringComparison.Ordinal) ? final[4..] : final;
    }

    /// <summary>The long-name form of an existing path, or null.</summary>
    private static string? LongPath(string full)
    {
        var buffer = new StringBuilder(260);
        uint length = GetLongPathNameW(full, buffer, (uint)buffer.Capacity);
        if (length > buffer.Capacity && length <= MaxLongPath)
        {
            buffer = new StringBuilder((int)length);
            length = GetLongPathNameW(full, buffer, (uint)buffer.Capacity);
        }

        return length > 0 && length <= buffer.Capacity ? buffer.ToString() : null;
    }

    private const uint FileShareAll = 0x1 | 0x2 | 0x4; // read, write, delete
    private const uint OpenExisting = 3;
    private const uint FileFlagBackupSemantics = 0x02000000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathNameW(string shortPath, StringBuilder longPath, uint bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, uint pathLength, uint flags);
}
