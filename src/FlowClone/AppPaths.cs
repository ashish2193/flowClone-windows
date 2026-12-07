namespace FlowClone;

public static class AppPaths
{
    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlowClone");

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");

    public static string LogDir => Path.Combine(DataDir, "logs");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(LogDir);
    }
}
