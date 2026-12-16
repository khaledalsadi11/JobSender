using System.Net.Mail;
using System.Text;
using JobSender.Core.Models;

namespace JobSender.Core.Services;

public static class MailComposer
{
    public static MailMessage Compose(JobRole role, AppSettings settings, string recipient)
    {
        if (string.IsNullOrWhiteSpace(settings.Email))
            throw new InvalidOperationException("Sender email is not configured. Open Settings first.");
        if (!File.Exists(role.ResumePath))
            throw new FileNotFoundException("CV attachment not found.", role.ResumePath);

        string fromName = string.IsNullOrWhiteSpace(settings.FullName) ? settings.Email : settings.FullName;
        var message = new MailMessage
        {
            From = new MailAddress(settings.Email, fromName),
            Subject = role.Subject,
            Body = role.Letter,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };
        try
        {
            message.To.Add(new MailAddress(recipient));
            var attachment = new Attachment(role.ResumePath, "application/pdf")
            {
                Name = Path.GetFileName(role.ResumePath)
            };
            message.Attachments.Add(attachment);
            return message;
        }
        catch
        {
            message.Dispose();
            throw;
        }
    }
}
