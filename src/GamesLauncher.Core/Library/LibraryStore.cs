using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GamesLauncher.Core.Model;

public sealed class LibraryStore
{
    private const string LibraryFile = "library.json";
    private const string SettingsFile = "settings.json";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _dataFolder;
    private readonly Func<string, Type, object?> _deserialize;
    private readonly TimeProvider _clock;
    private bool _libraryLoaded;
    private bool _libraryBlocked;
    private bool _settingsLoaded;
    private bool _settingsBlocked;

    public LibraryStore(string dataFolder)
        : this(dataFolder, (text, type) => JsonSerializer.Deserialize(text, type, JsonOptions))
    {
    }

    /// <summary>
    /// Test seam: replaces deserialization so unusual serializer failures can be simulated, and the
    /// clock that names a second backup of a corrupt file.
    /// </summary>
    internal LibraryStore(string dataFolder, Func<string, Type, object?> deserialize, TimeProvider? clock = null)
    {
        _dataFolder = dataFolder;
        _deserialize = deserialize;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Test seam: a fixed clock for the names of second backups.</summary>
    internal LibraryStore(string dataFolder, TimeProvider clock)
        : this(dataFolder, (text, type) => JsonSerializer.Deserialize(text, type, JsonOptions), clock)
    {
    }

    public LoadResult<Library> LoadLibrary()
    {
        var path = Path.Combine(_dataFolder, LibraryFile);
        _libraryLoaded = true;
        switch (TryReadText(path, out var text))
        {
            case ReadOutcome.NoFile:
                _libraryBlocked = false;
                return new(new Library(), null);
            case ReadOutcome.Unreadable:
                // Never overwrite a library we could not even read.
                _libraryBlocked = true;
                return new(new Library(),
                    $"{LibraryFile} could not be opened, so the list starts empty. It was left untouched and will not be overwritten.");
        }

        try
        {
            using (var doc = JsonDocument.Parse(text))
            {
                if (doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("schemaVersion", out var version)
                    && version.ValueKind == JsonValueKind.Number
                    && version.TryGetInt32(out var v) && v > 1)
                {
                    _libraryBlocked = true;
                    return new(new Library(),
                        $"The library file was written by a newer version of the launcher (schema {v}). It was left untouched and will not be overwritten.");
                }
            }

            var library = _deserialize(text, typeof(Library)) as Library
                ?? throw new JsonException("The library file is empty.");
            _libraryBlocked = false;
            Normalize(library);
            return new(library, null);
        }
        catch (Exception ex) when (IsUnusableContent(ex))
        {
            const string lost = $"{LibraryFile} could not be read, so the list starts empty.";
            if (TryBackUpCorrupt(path, out var backup))
            {
                _libraryBlocked = false;
                return new(new Library(), $"{lost} A copy was kept as {backup}.");
            }

            // Without a backup, saving would destroy the only copy.
            _libraryBlocked = true;
            return new(new Library(), $"{lost} No copy could be kept, so it was left untouched and will not be overwritten.");
        }
    }

    public void SaveLibrary(Library library)
    {
        if (!_libraryLoaded)
        {
            throw new InvalidOperationException("The library must be loaded before it is saved, so an existing file is never overwritten blindly.");
        }
        if (_libraryBlocked)
        {
            throw new InvalidOperationException(
                "The existing library file could not be loaded safely (newer schema, unreadable, or no backup) and must not be overwritten.");
        }
        WriteAtomic(Path.Combine(_dataFolder, LibraryFile), library);
    }

    public LoadResult<Settings> LoadSettings()
    {
        var path = Path.Combine(_dataFolder, SettingsFile);
        _settingsLoaded = true;
        switch (TryReadText(path, out var text))
        {
            case ReadOutcome.NoFile:
                _settingsBlocked = false;
                return new(new Settings(), null);
            case ReadOutcome.Unreadable:
                _settingsBlocked = true;
                return new(new Settings(),
                    $"{SettingsFile} could not be opened, so default settings are used. It was left untouched and will not be overwritten.");
        }

        try
        {
            var settings = _deserialize(text, typeof(Settings)) as Settings
                ?? throw new JsonException("The settings file is empty.");
            _settingsBlocked = false;
            return new(settings, null);
        }
        catch (Exception ex) when (IsUnusableContent(ex))
        {
            const string lost = $"{SettingsFile} could not be read, so default settings are used.";
            if (TryBackUpCorrupt(path, out var backup))
            {
                _settingsBlocked = false;
                return new(new Settings(), $"{lost} A copy was kept as {backup}.");
            }

            _settingsBlocked = true;
            return new(new Settings(), $"{lost} No copy could be kept, so it was left untouched and will not be overwritten.");
        }
    }

    public void SaveSettings(Settings settings)
    {
        if (!_settingsLoaded)
        {
            throw new InvalidOperationException("The settings must be loaded before they are saved, so an existing file is never overwritten blindly.");
        }
        if (_settingsBlocked)
        {
            throw new InvalidOperationException(
                "The existing settings file could not be loaded safely (unreadable, or no backup) and must not be overwritten.");
        }
        WriteAtomic(Path.Combine(_dataFolder, SettingsFile), settings);
    }

    private enum ReadOutcome { Read, NoFile, Unreadable }

    /// <summary>Reads the file directly: only "not found" counts as no file, so a file we cannot see is never mistaken for a missing one.</summary>
    private static ReadOutcome TryReadText(string path, out string text)
    {
        text = "";
        try
        {
            text = File.ReadAllText(path);
            return ReadOutcome.Read;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return ReadOutcome.NoFile;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ReadOutcome.Unreadable;
        }
    }

    /// <summary>Serializer failures on text that was read: bad JSON, or JSON of a shape the model cannot take.</summary>
    private static bool IsUnusableContent(Exception ex) =>
        ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException;

    /// <summary>Guarantees non-null lists, elements and required strings after deserialization.</summary>
    private static void Normalize(Library library)
    {
        library.Games = (library.Games ?? []).Where(g => g is not null).ToList();
        foreach (var game in library.Games)
        {
            game.DisplayName ??= "";
            game.NameKey ??= "";
            game.FolderPath ??= "";
            game.Entries = (game.Entries ?? [])
                .Where(e => e is not null && !string.IsNullOrEmpty(e.ExeRelativePath))
                .Select(e => e.Name is null ? e with { Name = Path.GetFileName(e.ExeRelativePath) } : e)
                .ToList();
            game.CandidateExes = NonNullStrings(game.CandidateExes);
            game.OtherDocuments = NonNullStrings(game.OtherDocuments);
            game.OlderVersions = (game.OlderVersions ?? [])
                .Where(o => o is not null && o.FolderPath is not null).ToList();
            game.DismissedFolders = NonNullStrings(game.DismissedFolders);
        }
    }

    private static List<string> NonNullStrings(List<string>? list) =>
        (list ?? []).Where(s => s is not null).ToList();

    /// <summary>
    /// Copies an unreadable file to "&lt;name&gt;.bad", or, when that backup already exists, to
    /// "&lt;name&gt;.&lt;date-time&gt;.bad", so an earlier backup is never overwritten. False if the copy could not be made.
    /// </summary>
    private bool TryBackUpCorrupt(string path, out string backupName)
    {
        var bad = path + ".bad";
        if (File.Exists(bad))
        {
            var stem = path + "." + _clock.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            bad = stem + ".bad";
            for (int n = 2; File.Exists(bad); n++)
            {
                bad = $"{stem}-{n}.bad";
            }
        }

        backupName = Path.GetFileName(bad);
        try
        {
            File.Copy(path, bad, overwrite: false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Writes "&lt;name&gt;.tmp", flushes it to the disk, then swaps it in with File.Replace, which keeps the
    /// previous file as "&lt;name&gt;.bak". A crash or power cut leaves the old or the new file whole.
    /// Where File.Replace is not supported (some network or FAT drives), the temp file is moved over.
    /// </summary>
    private void WriteAtomic<T>(string path, T value)
    {
        Directory.CreateDirectory(_dataFolder);
        var tmp = path + ".tmp";
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }

        if (File.Exists(path))
        {
            try
            {
                File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or PlatformNotSupportedException)
            {
                // Not supported on this drive: fall back to a plain move below.
            }
        }

        File.Move(tmp, path, overwrite: true);
    }
}
