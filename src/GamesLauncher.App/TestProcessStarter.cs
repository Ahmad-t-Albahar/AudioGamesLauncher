using System.Diagnostics;
using System.Text;
using GamesLauncher.Core.Launching;

namespace GamesLauncher.App;

/// <summary>
/// Test-only stand-in for <see cref="ShellProcessStarter"/>, used only when the environment variable
/// <see cref="EnvironmentVariable"/> holds a file path. It starts nothing: it appends one line per
/// start to that file, with the fields separated by tabs: FileName, Arguments, WorkingDirectory,
/// UseShellExecute. UI tests use it for readmes, websites and game folders, which the shell would
/// hand to a program already running on the owner's real desktop (Explorer or a browser), where the
/// hidden desktop cannot contain them.
/// </summary>
internal sealed class TestProcessStarter : IProcessStarter
{
    public const string EnvironmentVariable = "GAMESLAUNCHER_TEST_STARTER_LOG";

    private readonly string _path;

    public TestProcessStarter(string path) => _path = path;

    /// <summary>The starter to use: this one when the variable is set, otherwise the real shell.</summary>
    public static IProcessStarter Choose()
    {
        string? path = Environment.GetEnvironmentVariable(EnvironmentVariable);
        return string.IsNullOrWhiteSpace(path) ? new ShellProcessStarter() : new TestProcessStarter(path);
    }

    public void Start(ProcessStartInfo info)
    {
        string line = string.Join(
            '\t',
            Clean(info.FileName),
            Clean(info.Arguments),
            Clean(info.WorkingDirectory),
            info.UseShellExecute ? "shell" : "direct") + Environment.NewLine;

        // Written in one go, shared for reading, so a test polling the file never sees half a line.
        using var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        byte[] bytes = Encoding.UTF8.GetBytes(line);
        stream.Write(bytes, 0, bytes.Length);
        TestKeyLog.Write($"test starter: logged {line.TrimEnd()}");
    }

    private static string Clean(string? value) =>
        (value ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
}
