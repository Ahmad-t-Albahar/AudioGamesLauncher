namespace GamesLauncher.Core.Model;

public static class DataPaths
{
    public const string EnvironmentVariable = "GAMESLAUNCHER_DATA_DIR";

    /// <summary>
    /// The data folder: <c>GAMESLAUNCHER_DATA_DIR</c> when set, otherwise %AppData%\GamesLauncher.
    /// Does not create it.
    /// </summary>
    public static string Locate()
    {
        var folder = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(folder))
        {
            folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GamesLauncher");
        }

        return folder;
    }

    /// <summary>The data folder (see <see cref="Locate"/>), created if needed. Throws when it cannot be created.</summary>
    public static string Resolve()
    {
        var folder = Locate();
        Directory.CreateDirectory(folder);
        return folder;
    }
}
