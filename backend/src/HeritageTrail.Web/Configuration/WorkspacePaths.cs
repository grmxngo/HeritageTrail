namespace HeritageTrail.Web.Configuration;

/// <summary>
/// Locations the application reads from and writes to outside the web root.
/// </summary>
public static class WorkspacePaths
{
    /// <summary>
    /// Root folder for everything that must survive a new build: databases, uploads, mail, logs and keys.
    /// HT_DATA_ROOT overrides it (the test suite and Docker use that); by default it is %LOCALAPPDATA%\HeritageTrail\Semester,
    /// which keeps all of it out of the source repository.
    /// </summary>
    public static string DataRoot => Environment.GetEnvironmentVariable("HT_DATA_ROOT") is { Length: > 0 } path
        ? Path.GetFullPath(path)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HeritageTrail", "Semester");

    /// <summary>
    /// Finds the root of the source checkout, recognised by HeritageTrail.sln next to a "backend" folder, by
    /// walking up from the application folder. Used only to read the shared design tokens and brand files while
    /// developing; a published deployment carries its own copies, so falling back to the content root is fine.
    /// </summary>
    public static string RepositoryRoot(IWebHostEnvironment env)
    {
        var directory = new DirectoryInfo(env.ContentRootPath);
        while (directory is not null)
        {
            if ((File.Exists(Path.Combine(directory.FullName, "HeritageTrail.sln"))
                 || File.Exists(Path.Combine(directory.FullName, "HeritageTrail.slnx")))
                && Directory.Exists(Path.Combine(directory.FullName, "backend")))
            {
                return directory.FullName;
            }
            directory = directory.Parent;
        }
        return env.ContentRootPath;
    }
}
