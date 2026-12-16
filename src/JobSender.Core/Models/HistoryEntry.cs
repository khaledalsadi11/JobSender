namespace JobSender.Core;

/// <summary>An email the app has already sent, optionally with the time it was sent.</summary>
public sealed record HistoryEntry(DateTime? Timestamp, string Email, string RoleTitle);
