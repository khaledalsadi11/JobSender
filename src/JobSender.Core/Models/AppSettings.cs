namespace JobSender.Core.Models;

/// <summary>User-editable application settings. The SMTP password is stored separately (see SecretStore).</summary>
public sealed class AppSettings
{
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string TestEmail { get; set; } = "";
    public string SmtpHost { get; set; } = "smtp.gmail.com";
    public int SmtpPort { get; set; } = 587;
    public bool SmtpUseSsl { get; set; } = true;
    public int DelaySeconds { get; set; } = 15;
    public int DailyLimit { get; set; } = 50;
    /// <summary>Empty means: auto-detect the "Roles" folder next to the app, or use the app-data folder.</summary>
    public string RolesFolder { get; set; } = "";
    /// <summary>Sender email that completed the code verification flow (empty = not verified).</summary>
    public string VerifiedEmail { get; set; } = "";
}
