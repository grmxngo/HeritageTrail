namespace HeritageTrail.Web.Configuration;

/// <summary>
/// Locations the application reads from and writes to outside the web root.
/// </summary>
public static class WorkspacePaths
{
    /// <summary>
    /// Root folder for everything that must survive a new build: databases, uploads, mail, logs and keys.
    /// HT_DATA_ROOT overrides it (the test suite and Docker use that); by default it is %LOCALAPPDATA%\HeritageTrail\App,
    /// which keeps all of it out of the source repository.
    /// </summary>
    public static string DataRoot => Environment.GetEnvironmentVariable("HT_DATA_ROOT") is { Length: > 0 } path
        ? Path.GetFullPath(path)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HeritageTrail", "App");
}
