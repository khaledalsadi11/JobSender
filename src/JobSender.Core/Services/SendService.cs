using System.Net.Mail;
using JobSender.Core.Models;

namespace JobSender.Core.Services;

public enum SendOutcome
{
    Sent,
    Failed,
    Skipped,
    Fatal
}

public sealed record SendEvent(string Email, SendOutcome Outcome, string Message, int Index, int Total);

public sealed class SendSummary
{
    public int Sent { get; set; }
    public int Failed { get; set; }
    public int Skipped { get; set; }
    public bool Cancelled { get; set; }
    public string? FatalError { get; set; }
    public int Attempted => Sent + Failed;
}

/// <summary>
/// Sends one individual email per recipient, with a delay between messages, a daily cap and
/// permanent history logging so the same address is never contacted twice.
/// </summary>
public sealed class SendService
{
    private readonly HistoryStore _history;

    public SendService(HistoryStore history) => _history = history;

    public int RemainingToday(AppSettings settings)
    {
        int limit = Math.Max(0, settings.DailyLimit);
        return Math.Max(0, limit - _history.CountToday());
    }

    public async Task<SendSummary> SendAsync(
        JobRole role,
        AppSettings settings,
        string password,
        IReadOnlyList<string> recipients,
        Action<SendEvent>? onEvent = null,
        CancellationToken cancellationToken = default)
    {
        var summary = new SendSummary();
        int total = recipients.Count;
        if (total == 0) return summary;

        // Never re-contact an address that is already in the history.
        var sentEmails = _history.SentEmails();
        var alreadySent = recipients.Where(sentEmails.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var queue = recipients.Where(email => !alreadySent.Contains(email)).ToList();
        foreach (string email in recipients.Where(alreadySent.Contains))
        {
            summary.Skipped++;
            onEvent?.Invoke(new SendEvent(email, SendOutcome.Skipped, "Already contacted previously", 0, total));
        }
        if (queue.Count == 0) return summary;

        int allowance = RemainingToday(settings);
        if (allowance <= 0)
        {
            summary.Skipped += queue.Count;
            summary.FatalError = $"Daily limit reached ({settings.DailyLimit} emails/day). Raise the limit in Settings or continue tomorrow.";
            foreach (string email in queue)
                onEvent?.Invoke(new SendEvent(email, SendOutcome.Skipped, "Daily limit reached", 0, total));
            return summary;
        }

        SmtpClient client;
        try
        {
            client = SmtpMailSender.CreateClient(settings, password);
        }
        catch (Exception ex)
        {
            summary.FatalError = ex.Message;
            summary.Skipped += queue.Count;
            onEvent?.Invoke(new SendEvent(queue[0], SendOutcome.Fatal, ex.Message, 0, total));
            return summary;
        }

        var delay = TimeSpan.FromSeconds(Math.Max(0, settings.DelaySeconds));
        int index = 0;
        using (client)
        {
            for (; index < queue.Count; index++)
            {
                string email = queue[index];
                if (summary.Attempted >= allowance)
                {
                    summary.Skipped++;
                    onEvent?.Invoke(new SendEvent(email, SendOutcome.Skipped, "Daily limit reached", index + 1, total));
                    continue;
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    summary.Cancelled = true;
                    break;
                }

                if (index > 0 && delay > TimeSpan.Zero)
                {
                    try
                    {
                        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        summary.Cancelled = true;
                        break;
                    }
                }

                try
                {
                    using var message = MailComposer.Compose(role, settings, email);
                    await Task.Run(() => client.Send(message), CancellationToken.None).ConfigureAwait(false);
                    _history.Append(email, role.Title);
                    summary.Sent++;
                    onEvent?.Invoke(new SendEvent(email, SendOutcome.Sent, "Accepted by the mail server", index + 1, total));
                }
                catch (SmtpFailedRecipientException ex)
                {
                    summary.Failed++;
                    onEvent?.Invoke(new SendEvent(email, SendOutcome.Failed, SmtpMailSender.DescribeError(ex), index + 1, total));
                }
                catch (SmtpException ex)
                {
                    // Authentication / connection problems affect every remaining recipient: stop immediately.
                    summary.FatalError = SmtpMailSender.DescribeError(ex);
                    summary.Failed++;
                    onEvent?.Invoke(new SendEvent(email, SendOutcome.Fatal, summary.FatalError, index + 1, total));
                    index++;
                    break;
                }
                catch (Exception ex)
                {
                    summary.Failed++;
                    onEvent?.Invoke(new SendEvent(email, SendOutcome.Failed, SmtpMailSender.DescribeError(ex), index + 1, total));
                }
            }
        }

        if (summary.Cancelled)
        {
            for (int rest = index; rest < queue.Count; rest++)
            {
                summary.Skipped++;
                onEvent?.Invoke(new SendEvent(queue[rest], SendOutcome.Skipped, "Cancelled", rest + 1, total));
            }
        }

        return summary;
    }
}
