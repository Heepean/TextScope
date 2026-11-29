namespace TextScope.Infrastructure;

/// <summary>
/// All local application paths in one place. The root can be redirected so tests never
/// touch the real user profile.
/// </summary>
public sealed class AppDataPaths
{
    public AppDataPaths()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TextScope"))
    {
    }

    public AppDataPaths(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        RootDirectory = Path.GetFullPath(rootDirectory);
    }

    public string RootDirectory { get; }

    public string SettingsFile => Path.Combine(RootDirectory, "settings.json");

    public string HistoryFile => Path.Combine(RootDirectory, "history.json");

    public string LogsDirectory => Path.Combine(RootDirectory, "logs");

    public string LogFile => Path.Combine(LogsDirectory, "app.log");

    public string BackupsDirectory => Path.Combine(RootDirectory, "backups");

    /// <summary>Creates the directory tree if it does not exist yet.</summary>
    public void EnsureCreated()
    {
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(BackupsDirectory);
    }
}
