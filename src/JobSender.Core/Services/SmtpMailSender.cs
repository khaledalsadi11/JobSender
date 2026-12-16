using System.Net;
using System.Net.Mail;
using JobSender.Core.Models;

namespace JobSender.Core.Services;

public static class SmtpMailSender
{
    /// <summary>App passwords are shown with spaces by Google; strip them before logging in.</summary>
    public static string NormalizePassword(string password) =>
        new string(password.Where(ch => !char.IsWhiteSpace(ch)).ToArray());

    public static SmtpClient CreateClient(AppSettings settings, string password)
    {
        if (string.IsNullOrWhiteSpace(settings.SmtpHost))
            throw new InvalidOperationException("SMTP server is not configured.");
        if (string.IsNullOrWhiteSpace(settings.Email))
            throw new InvalidOperationException("Sender email is not configured.");
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("SMTP password is missing. Save it in Settings.");
        return new SmtpClient(settings.SmtpHost.Trim(), settings.SmtpPort)
        {
            EnableSsl = settings.SmtpUseSsl,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(settings.Email.Trim(), NormalizePassword(password)),
            Timeout = 30000
        };
    }

    /// <summary>Writes the composed email as a .eml file in <paramref name="folder"/> and returns the file path.</summary>
    public static string Preview(JobRole role, AppSettings settings, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (string old in Directory.EnumerateFiles(folder, "*.eml")) File.Delete(old);
        using (var client = new SmtpClient("localhost")
               {
                   DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
                   PickupDirectoryLocation = folder
               })
        using (var message = MailComposer.Compose(role, settings, string.IsNullOrWhiteSpace(settings.TestEmail) ? settings.Email : settings.TestEmail))
        {
            client.Send(message);
        }
        return Directory.EnumerateFiles(folder, "*.eml").OrderByDescending(File.GetLastWriteTimeUtc).First();
    }

    public static async Task SendTestAsync(JobRole role, AppSettings settings, string password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(settings.TestEmail))
            throw new InvalidOperationException("Set a test email address in Settings first.");
        using var client = CreateClient(settings, password);
        using var message = MailComposer.Compose(role, settings, settings.TestEmail.Trim());
        await Task.Run(() => client.Send(message), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sends a 6-digit verification code to the configured sender email so the user can prove it is theirs.</summary>
    public static async Task SendVerificationAsync(AppSettings settings, string password, string code, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(settings.Email))
            throw new InvalidOperationException("Enter your sender email in Settings first.");
        string address = settings.Email.Trim();
        string name = string.IsNullOrWhiteSpace(settings.FullName) ? address : settings.FullName.Trim();
        using var client = CreateClient(settings, password);
        using var message = new MailMessage
        {
            From = new MailAddress(address, name),
            Subject = "Your KHD_JobSender verification code",
            Body = $"Hi {name},\r\n\r\nYour KHD_JobSender verification code is:\r\n\r\n    {code}\r\n\r\n" +
                   "Enter this code in KHD_JobSender → Settings → Email verification. It expires in 15 minutes.\r\n\r\n" +
                   "If you did not request this, you can ignore this email.",
            BodyEncoding = System.Text.Encoding.UTF8,
            SubjectEncoding = System.Text.Encoding.UTF8,
            IsBodyHtml = false,
            To = { new MailAddress(address) }
        };
        await Task.Run(() => client.Send(message), cancellationToken).ConfigureAwait(false);
    }

    public static string DescribeError(Exception error)
    {
        if (error is SmtpFailedRecipientException recipient)
            return $"Recipient rejected: {recipient.StatusCode} {recipient.Message}".Trim();
        if (error is SmtpException smtp)
        {
            string hint = smtp.StatusCode switch
            {
                SmtpStatusCode.ClientNotPermitted => "Authentication failed. Check the email address and app password (Gmail requires an App Password with 2-Step Verification enabled).",
                SmtpStatusCode.GeneralFailure when smtp.Message.Contains("authentication", StringComparison.OrdinalIgnoreCase)
                    || smtp.Message.Contains("5.7.8", StringComparison.OrdinalIgnoreCase)
                    || smtp.Message.Contains("credentials", StringComparison.OrdinalIgnoreCase)
                    => "Authentication failed. Check the email address and app password (Gmail requires an App Password with 2-Step Verification enabled).",
                SmtpStatusCode.MustIssueStartTlsFirst => "The server requires STARTTLS on port 587. Check the SMTP port.",
                SmtpStatusCode.TransactionFailed => "The server rejected the message. You may have hit a sending limit or the content was flagged.",
                _ => smtp.InnerException != null && !string.IsNullOrWhiteSpace(smtp.InnerException.Message)
                    ? $"{smtp.Message} ({smtp.InnerException.Message})"
                    : smtp.Message
            };
            return hint;
        }
        return error.Message;
    }
}
