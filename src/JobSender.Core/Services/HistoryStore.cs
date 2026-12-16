using System.Globalization;
using JobSender.Core.Models;

namespace JobSender.Core.Services;

/// <summary>
/// Append-only send log used to avoid contacting the same address twice.
/// Line format: <c>yyyy-MM-dd HH:mm:ss|email|role title</c>. Older lines (<c>email|role</c>) are still read.
/// </summary>
public sealed class HistoryStore
{
    private static readonly object FileLock = new();
    private readonly string _file;

    public HistoryStore(string? file = null)
    {
        _file = file ?? AppPaths.HistoryFile;
        MigrateLegacyHistory();
    }

    public string FilePath => _file;

    /// <summary>Copies the history from the old console app (My Documents) the first time the new app runs.</summary>
    private void MigrateLegacyHistory()
    {
        try
        {
            if (File.Exists(_file)) return;
            string legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "JobSender_History.txt");
            if (!File.Exists(legacy)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            lock (FileLock) File.Copy(legacy, _file);
        }
        catch
        {
            // Migration is best-effort; never block startup because of it.
        }
    }

    public IReadOnlyList<HistoryEntry> Load()
    {
        lock (FileLock)
        {
            var entries = new List<HistoryEntry>();
            if (!File.Exists(_file)) return entries;
            string[] lines;
            using (var stream = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream))
            {
                lines = reader.ReadToEnd().Split('\n');
            }
            foreach (string raw in lines)
            {
                var entry = Parse(raw.Trim());
                if (entry != null) entries.Add(entry);
            }
            return entries;
        }
    }

    public HashSet<string> SentEmails()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Load()) set.Add(entry.Email);
        return set;
    }

    public int CountToday()
    {
        var today = DateTime.Today;
        int count = 0;
        foreach (var entry in Load())
            if (entry.Timestamp?.Date == today) count++;
        return count;
    }

    public void Append(string email, string roleTitle)
    {
        lock (FileLock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}|{email}|{roleTitle}{Environment.NewLine}";
            using var stream = new FileStream(_file, FileMode.Append, FileAccess.Write, FileShare.Read);
            using var writer = new StreamWriter(stream);
            writer.Write(line);
        }
    }

    public void Clear()
    {
        lock (FileLock)
        {
            if (File.Exists(_file)) File.Delete(_file);
        }
    }

    private static HistoryEntry? Parse(string line)
    {
        if (line.Length == 0) return null;
        string[] parts = line.Split('|');
        if (parts.Length >= 3 &&
            DateTime.TryParseExact(parts[0].Trim(), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime timestamp))
        {
            string rest = string.Join('|', parts.Skip(1)).Trim();
            int split = rest.IndexOf('|');
            if (split <= 0) return null;
            return new HistoryEntry(timestamp, rest[..split].Trim(), rest[(split + 1)..].Trim());
        }
        if (parts.Length >= 2)
            return new HistoryEntry(null, parts[0].Trim(), string.Join('|', parts.Skip(1)).Trim());
        return null;
    }
}
