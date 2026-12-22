namespace HeritageTrail.Web.Configuration;

/// <summary>Locations of files the server keeps between restarts.</summary>
public static class WorkspacePaths
{
    /// <summary>The data folder: HT_DATA_ROOT when set, otherwise the /data volume in Docker.</summary>
    public static string DataRoot => Path.GetFullPath(Environment.GetEnvironmentVariable("HT_DATA_ROOT") ?? "/data");
}
