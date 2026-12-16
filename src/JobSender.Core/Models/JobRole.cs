namespace JobSender.Core.Models;

/// <summary>A job application bundle: one role, one tailored letter, one CV and a list of recipients.</summary>
public sealed class JobRole
{
    public string FolderPath { get; init; } = "";
    public string Title { get; init; } = "";
    public string Subject { get; init; } = "";
    public string Letter { get; init; } = "";
    public string ResumePath { get; init; } = "";
    public IReadOnlyList<string> Recipients { get; init; } = Array.Empty<string>();

    public string FolderName => Path.GetFileName(FolderPath);
    public string ResumeFileName => Path.GetFileName(ResumePath);
}
