using System.Text;
using JobSender.Core.Models;

namespace JobSender.Core.Services;

/// <summary>Input for creating or updating a role from the UI.</summary>
public sealed class RoleDraft
{
    public string Title { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Letter { get; set; } = "";
    public string RecipientsText { get; set; } = "";
    /// <summary>Folder where a new role is created (ignored when updating an existing role).</summary>
    public string RolesFolder { get; set; } = "";
    /// <summary>Path of a new PDF chosen by the user; when null the existing CV is kept.</summary>
    public string? NewResumeSourcePath { get; set; }
    /// <summary>Resume currently attached to the role when editing.</summary>
    public string? ExistingResumePath { get; set; }
}

public sealed record RoleLoadResult(IReadOnlyList<JobRole> Roles, IReadOnlyList<string> Errors);

/// <summary>Loads, creates, edits and deletes roles stored in the roles folder.</summary>
public sealed class RoleRepository
{
    public string ResolveRolesFolder(string? configuredFolder)
    {
        if (!string.IsNullOrWhiteSpace(configuredFolder))
        {
            string expanded = Environment.ExpandEnvironmentVariables(configuredFolder.Trim());
            if (!Path.IsPathRooted(expanded)) expanded = Path.Combine(AppPaths.Root, expanded);
            Directory.CreateDirectory(expanded);
            return Path.GetFullPath(expanded);
        }

        Directory.CreateDirectory(AppPaths.DefaultRolesFolder);
        return AppPaths.DefaultRolesFolder;
    }


    public RoleLoadResult LoadAll(string rolesFolder, string senderName)
    {
        var roles = new List<JobRole>();
        var errors = new List<string>();
        if (!Directory.Exists(rolesFolder)) return new RoleLoadResult(roles, errors);

        IEnumerable<string> folders;
        try
        {
            folders = Directory.EnumerateDirectories(rolesFolder)
                .Where(folder => !Path.GetFileName(folder).StartsWith('.'))
                .OrderBy(folder => Path.GetFileName(folder), StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            errors.Add($"Cannot read roles folder: {ex.Message}");
            return new RoleLoadResult(roles, errors);
        }

        foreach (string folder in folders)
        {
            try
            {
                roles.Add(LoadRole(folder, senderName));
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(folder)}: {ex.Message}");
            }
        }
        try
        {
            string path = OrderFile(rolesFolder);
            if (File.Exists(path))
            {
                var ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in File.ReadLines(path)) ranks.TryAdd(name, ranks.Count);
                roles = roles.OrderBy(r => ranks.GetValueOrDefault(r.FolderName, int.MaxValue)).ToList();
            }
        }
        catch (IOException ex) { errors.Add(ex.Message); }
        catch (UnauthorizedAccessException ex) { errors.Add(ex.Message); }
        return new RoleLoadResult(roles, errors);
    }

    private static string OrderFile(string folder)
    {
        var key = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (OperatingSystem.IsWindows()) key = key.ToUpperInvariant();
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(AppPaths.Root, "RoleOrder", hash + ".txt");
    }

    public void SaveOrder(string folder, IEnumerable<string> names)
    {
        var path = OrderFile(folder);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllLines(temp, names);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    public JobRole LoadRole(string folder, string senderName)
    {
        string fileName = Path.GetFileName(folder);
        string title = ReadRequired(folder, "Title.txt", fileName);
        string letter = StripLegacyHeader(ReadRequired(folder, "CoverLetter.txt", fileName));
        if (letter.Length == 0) throw new InvalidDataException("Cover letter is empty.");

        string? subject = ReadOptional(folder, "Subject.txt");
        if (string.IsNullOrWhiteSpace(subject))
            subject = string.IsNullOrWhiteSpace(senderName) ? title : $"{title} - {senderName}";

        string recipientsText = ReadOptional(folder, "Recipients.txt") ?? "";
        var parsed = RecipientParser.Parse(recipientsText);
        if (parsed.Invalid.Count > 0)
            throw new InvalidDataException($"Invalid recipient(s): {string.Join(", ", parsed.Invalid.Take(3))}");

        string[] pdfs = Directory.EnumerateFiles(folder)
            .Where(path => string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (pdfs.Length == 0) throw new InvalidDataException("No CV PDF found in the role folder.");
        string resume = pdfs.FirstOrDefault(path => Path.GetFileName(path).Contains("CV", StringComparison.OrdinalIgnoreCase)) ?? pdfs[0];

        return new JobRole
        {
            FolderPath = folder,
            Title = title,
            Subject = subject.Trim(),
            Letter = letter,
            ResumePath = resume,
            Recipients = parsed.Valid
        };
    }

    /// <summary>Creates a new role folder, or updates <paramref name="existingFolder"/> when provided.</summary>
    public JobRole Save(RoleDraft draft, string? existingFolder, string senderName)
    {
        string title = draft.Title.Trim();
        string letter = StripLegacyHeader(draft.Letter);
        if (title.Length == 0) throw new InvalidDataException("Job title is required.");
        if (letter.Length == 0) throw new InvalidDataException("Cover letter is required.");

        var parsed = RecipientParser.Parse(draft.RecipientsText);
        if (parsed.Invalid.Count > 0)
            throw new InvalidDataException($"Invalid email address(es): {string.Join(", ", parsed.Invalid.Take(5))}");

        string folder;
        if (!string.IsNullOrWhiteSpace(existingFolder))
        {
            folder = existingFolder;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(draft.RolesFolder)) throw new InvalidDataException("Roles folder is unknown.");
            Directory.CreateDirectory(draft.RolesFolder);
            folder = CreateUniqueFolder(draft.RolesFolder, Slugify(title));
        }
        Directory.CreateDirectory(folder);

        // CV handling: copy a newly chosen PDF, otherwise keep the existing one.
        string? newSource = draft.NewResumeSourcePath;
        string existingResume = draft.ExistingResumePath ?? "";
        string slug = Slugify(title);
        string target = Path.Combine(folder, $"{slug}_CV.pdf");
        if (!string.IsNullOrWhiteSpace(newSource))
        {
            if (!File.Exists(newSource)) throw new InvalidDataException("The selected CV file was not found.");
            if (!string.Equals(Path.GetExtension(newSource), ".pdf", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The CV must be a PDF file.");
            foreach (string old in Directory.EnumerateFiles(folder).Where(p => string.Equals(Path.GetExtension(p), ".pdf", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                if (!string.Equals(Path.GetFullPath(old), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                    File.Delete(old);
            }
            if (!string.Equals(Path.GetFullPath(newSource), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                File.Copy(newSource, target, overwrite: true);
        }
        else if (!string.IsNullOrWhiteSpace(existingResume) && File.Exists(existingResume))
        {
            string current = Path.Combine(folder, Path.GetFileName(existingResume));
            if (!File.Exists(current) && !string.Equals(Path.GetFullPath(existingResume), Path.GetFullPath(current), StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(folder);
                File.Copy(existingResume, current, overwrite: true);
            }
        }
        else
        {
            throw new InvalidDataException("Choose a CV PDF file.");
        }

        string subject = draft.Subject.Trim();
        if (subject.Length == 0)
            subject = string.IsNullOrWhiteSpace(senderName) ? title : $"{title} - {senderName}";

        File.WriteAllText(Path.Combine(folder, "Title.txt"), title, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(folder, "Subject.txt"), subject, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(folder, "CoverLetter.txt"), letter, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(folder, "Recipients.txt"), string.Join(Environment.NewLine, parsed.Valid), new UTF8Encoding(false));

        return LoadRole(folder, senderName);
    }

    public void Delete(JobRole role, string rolesFolder)
    {
        string folder = Path.GetFullPath(role.FolderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string root = Path.GetFullPath(rolesFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string? parent = Path.GetDirectoryName(folder);
        if (!string.Equals(parent, root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Refusing to delete a folder outside the roles folder.");
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    public static string Slugify(string text)
    {
        var builder = new StringBuilder();
        bool lastUnderscore = false;
        foreach (char ch in text.Trim())
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
                lastUnderscore = false;
            }
            else if (!lastUnderscore && builder.Length > 0)
            {
                builder.Append('_');
                lastUnderscore = true;
            }
            if (builder.Length >= 60) break;
        }
        string slug = builder.ToString().Trim('_');
        return slug.Length == 0 ? "Role" : slug;
    }

    private static string CreateUniqueFolder(string rolesFolder, string slug)
    {
        string candidate = Path.Combine(rolesFolder, slug);
        int suffix = 2;
        while (Directory.Exists(candidate))
        {
            candidate = Path.Combine(rolesFolder, $"{slug}_{suffix}");
            suffix++;
        }
        return candidate;
    }

    /// <summary>Old role folders start the letter with a "Role: Title" marker line; keep it out of the email body.</summary>
    private static string StripLegacyHeader(string letter)
    {
        string trimmed = letter.Replace("\r\n", "\n").Trim();
        if (trimmed.StartsWith("Role:", StringComparison.OrdinalIgnoreCase))
        {
            int newline = trimmed.IndexOf('\n');
            trimmed = newline >= 0 ? trimmed[(newline + 1)..].Trim() : "";
        }
        return trimmed;
    }

    private static string ReadRequired(string folder, string file, string folderName)
    {
        string path = Path.Combine(folder, file);
        if (!File.Exists(path)) throw new InvalidDataException($"{file} is missing.");
        string value = File.ReadAllText(path).Trim();
        if (value.Length == 0) throw new InvalidDataException($"{file} is empty.");
        return value;
    }

    private static string? ReadOptional(string folder, string file)
    {
        string path = Path.Combine(folder, file);
        return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
    }
}
