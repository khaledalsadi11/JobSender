using JobSender.Core.Models;
using JobSender.Core.Services;

namespace JobSender.App.Services;

/// <summary>Shared application state used by every view-model.</summary>
public sealed class AppServices
{
    public SettingsStore SettingsStore { get; } = new();
    public HistoryStore History { get; } = new();
    public RoleRepository Roles { get; } = new();
    public SendService Sender { get; }
    public AppSettings Settings { get; private set; }
    public string RolesFolder { get; private set; }

    public event Action? SettingsChanged;
    public event Action? HistoryChanged;

    public AppServices()
    {
        Settings = SettingsStore.Load();
        RolesFolder = Roles.ResolveRolesFolder(Settings.RolesFolder);
        Sender = new SendService(History);
    }

    public void SaveSettings(AppSettings settings)
    {
        SettingsStore.Save(settings);
        Settings = settings;
        RolesFolder = Roles.ResolveRolesFolder(settings.RolesFolder);
        SettingsChanged?.Invoke();
    }

    public void NotifyHistoryChanged() => HistoryChanged?.Invoke();

    public string? GetPassword()
    {
        string? saved = SecretStore.Load();
        if (!string.IsNullOrEmpty(saved)) return saved;
        string? env = Environment.GetEnvironmentVariable("GMAIL_APP_PASSWORD");
        return string.IsNullOrWhiteSpace(env) ? null : env;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Settings.FullName) &&
        !string.IsNullOrWhiteSpace(Settings.Email) &&
        !string.IsNullOrWhiteSpace(Settings.SmtpHost) &&
        GetPassword() != null;
}
