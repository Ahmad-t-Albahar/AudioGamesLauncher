using System.Diagnostics;

namespace GamesLauncher.Core.Launching;

public interface IProcessStarter
{
    void Start(ProcessStartInfo info);
}

/// <summary>Starts processes for real through the Windows shell.</summary>
public sealed class ShellProcessStarter : IProcessStarter
{
    public void Start(ProcessStartInfo info)
    {
        using var process = Process.Start(info);
    }
}
