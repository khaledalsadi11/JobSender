using System.Text;
using JobSender.Core.Models;
using JobSender.Core.Services;

namespace JobSender.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            var settingsStore = new SettingsStore();
            var settings = settingsStore.Load();
            var history = new HistoryStore();
            var repository = new RoleRepository();
            string rolesFolder = repository.ResolveRolesFolder(settings.RolesFolder);
            var load = repository.LoadAll(rolesFolder, settings.FullName);
            foreach (string error in load.Errors) Console.Error.WriteLine("Skipped: " + error);
            var roles = load.Roles;

            if (args.SequenceEqual(new[] { "--check" }))
            {
                // Validation should work even before the user fills in Settings.
                var checkSettings = new AppSettings
                {
                    FullName = string.IsNullOrWhiteSpace(settings.FullName) ? "Preview" : settings.FullName,
                    Email = string.IsNullOrWhiteSpace(settings.Email) ? "preview@local.test" : settings.Email,
                    TestEmail = string.IsNullOrWhiteSpace(settings.TestEmail) ? "preview@local.test" : settings.TestEmail
                };
                int count = 0;
                foreach (var item in roles)
                {
                    foreach (string email in item.Recipients)
                    {
                        using var message = MailComposer.Compose(item, checkSettings, email);
                        if (message.To.Single().Address != email || message.Attachments.Single().ContentStream.Length == 0)
                            throw new InvalidDataException(item.Title);
                        count++;
                    }
                    SmtpMailSender.Preview(item, checkSettings, Path.Combine(Environment.CurrentDirectory, "Checks", RoleRepository.Slugify(item.Title)));
                }
                Console.WriteLine($"Checked {roles.Count} roles and {count} applications locally.");
                return 0;
            }
            if (args.Length != 0) return 1;

            for (int i = 0; i < roles.Count; i++)
                Console.WriteLine($"{i + 1,2}. {roles[i].Title} ({roles[i].Recipients.Count})");
            Console.Write("Role number: ");
            if (!int.TryParse(Console.ReadLine(), out int number) || number < 1 || number > roles.Count)
                return 1;

            var role = roles[number - 1];
            Console.WriteLine($"Subject: {role.Subject}\nCV: {Path.GetFileName(role.ResumePath)}\n\n{role.Letter}");
            Console.Write("\n1. Local preview   2. Test email   3. Send to recipients   0. Exit\nChoice: ");
            switch (Console.ReadLine())
            {
                case "1":
                    string folder = Path.Combine(Environment.CurrentDirectory, "Previews", RoleRepository.Slugify(role.Title));
                    string file = SmtpMailSender.Preview(role, settings, folder);
                    Console.WriteLine($"Preview saved: {file}");
                    break;
                case "2":
                    {
                        string? password = LoadPassword();
                        using var smtp = SmtpMailSender.CreateClient(settings, password ?? "");
                        using var message = MailComposer.Compose(role, settings, settings.TestEmail);
                        smtp.Send(message);
                        Console.WriteLine($"Test accepted for {settings.TestEmail}");
                        break;
                    }
                case "3":
                    {
                        var sent = history.SentEmails();
                        var pending = role.Recipients.Where(email => !sent.Contains(email)).ToArray();
                        Console.WriteLine($"Previously contacted: {role.Recipients.Count - pending.Length}");
                        if (pending.Length == 0) break;
                        foreach (string email in pending) Console.WriteLine(email);
                        Console.Write($"Send {pending.Length} individual applications? Type SEND: ");
                        if (Console.ReadLine() != "SEND") break;
                        string? password = LoadPassword();
                        var service = new SendService(history);
                        var summary = service.SendAsync(role, settings, password ?? "", pending,
                            e => Console.WriteLine($"  [{e.Outcome}] {e.Email} {e.Message}")).GetAwaiter().GetResult();
                        if (summary.FatalError != null) Console.Error.WriteLine("Stopped: " + summary.FatalError);
                        Console.WriteLine($"Accepted: {summary.Sent} | Failed: {summary.Failed} | Skipped: {summary.Skipped}");
                        break;
                    }
            }
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static string? LoadPassword()
    {
        string? saved = SecretStore.Load();
        if (!string.IsNullOrEmpty(saved)) return saved;
        string? env = Environment.GetEnvironmentVariable("GMAIL_APP_PASSWORD");
        return string.IsNullOrWhiteSpace(env) ? null : env;
    }
}
