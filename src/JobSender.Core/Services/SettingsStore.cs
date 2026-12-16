using System.Text.Json;
using JobSender.Core.Models;

namespace JobSender.Core.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _file;

    public SettingsStore(string? file = null) => _file = file ?? AppPaths.SettingsFile;

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_file)) return new AppSettings();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file), JsonOptions) ?? new AppSettings();
            return Normalize(settings);
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.WriteAllText(_file, JsonSerializer.Serialize(Normalize(settings), JsonOptions));
    }

    public static bool IsGmail(string? email) =>
        email?.Trim().EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) == true ||
        email?.Trim().EndsWith("@googlemail.com", StringComparison.OrdinalIgnoreCase) == true;

    private static AppSettings Normalize(AppSettings s)
    {
        if (IsGmail(s.Email))
        {
            s.SmtpHost = "smtp.gmail.com";
            s.SmtpPort = 587;
            s.SmtpUseSsl = true;
        }
        if (string.IsNullOrWhiteSpace(s.SmtpHost)) s.SmtpHost = "smtp.gmail.com";
        if (s.SmtpPort is <= 0 or > 65535) s.SmtpPort = 587;
        if (s.DelaySeconds < 0) s.DelaySeconds = 0;
        if (s.DailyLimit <= 0) s.DailyLimit = 50;
        return s;
    }
}
