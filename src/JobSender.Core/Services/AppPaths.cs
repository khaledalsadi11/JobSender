namespace JobSender.Core.Services;

public static class AppPaths
{
    public static string Root { get; } = ResolveRoot();

    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string SecretFile => Path.Combine(Root, "smtp.secret");
    public static string HistoryFile => Path.Combine(Root, "history.txt");
    public static string AvatarFile => Path.Combine(Root, "avatar.img");
    public static string PreviewsFolder => Path.Combine(Root, "Previews");
    public static string DefaultRolesFolder => Path.Combine(Root, "Roles");

    private static string ResolveRoot()
    {
        string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = AppContext.BaseDirectory;
        return Path.Combine(baseDir, "KHD_JobSender");
    }
}
