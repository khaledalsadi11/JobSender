using System.Net.Mail;

namespace JobSender.Core.Services;

public sealed record RecipientParseResult(IReadOnlyList<string> Valid, IReadOnlyList<string> Invalid);

/// <summary>Parses a free-form list of recipients (one per line, or separated by commas/semicolons).</summary>
public static class RecipientParser
{
    public static RecipientParseResult Parse(string? text)
    {
        var valid = new List<string>();
        var invalid = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(text)) return new RecipientParseResult(valid, invalid);

        foreach (string line in text.Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string token = line.Trim();
            if (token.Length == 0 || token.StartsWith('#')) continue;
            try
            {
                var address = new MailAddress(token).Address;
                if (!address.Contains('@') || address.EndsWith('@') || address.StartsWith('@'))
                    throw new FormatException();
                if (seen.Add(address)) valid.Add(address);
            }
            catch
            {
                invalid.Add(token);
            }
        }
        return new RecipientParseResult(valid, invalid);
    }
}
