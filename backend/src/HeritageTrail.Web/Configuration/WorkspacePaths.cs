namespace HeritageTrail.Web.Configuration;

public static class WorkspacePaths
{
    public static string DataRoot => Path.GetFullPath(Environment.GetEnvironmentVariable("HT_DATA_ROOT") ?? "/data");
}
