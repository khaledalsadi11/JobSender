using System.Security.Cryptography;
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
    public event Action? ProfileChanged;
    public event Action<string, string>? Notified;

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

    public void NotifyProfileChanged() => ProfileChanged?.Invoke();

    /// <summary>Adds an in-app notification (shown under the bell in the workspace header).</summary>
    public void Notify(string title, string message) => Notified?.Invoke(title, message);

    public string? GetPassword()
    {
        string? saved = SecretStore.Load();
        if (!string.IsNullOrEmpty(saved)) return saved;
        string? env = Environment.GetEnvironmentVariable("GMAIL_APP_PASSWORD");
        return string.IsNullOrWhiteSpace(env) ? null : env;
    }

    public bool IsEmailVerified =>
        !string.IsNullOrWhiteSpace(Settings.Email) &&
        string.Equals(Settings.VerifiedEmail?.Trim(), Settings.Email.Trim(), StringComparison.OrdinalIgnoreCase);

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Settings.FullName) &&
        !string.IsNullOrWhiteSpace(Settings.Email) &&
        !string.IsNullOrWhiteSpace(Settings.SmtpHost) &&
        GetPassword() != null;

    public static string GenerateVerificationCode() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
}
