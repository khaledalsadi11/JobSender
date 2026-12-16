using Avalonia.Media;

namespace JobSender.App.ViewModels;

/// <summary>Brush palette shared by view-models (kept in sync with the colours in App.axaml).</summary>
public static class Palette
{
    public static readonly IBrush Primary = Brush("#F97316");
    public static readonly IBrush Cyan = Brush("#F97316");
    public static readonly IBrush Success = Brush("#16A34A");
    public static readonly IBrush Danger = Brush("#DC2626");
    public static readonly IBrush Warning = Brush("#D97706");
    public static readonly IBrush Muted = Brush("#6B7280");
    public static readonly IBrush TextPrimary = Brush("#1F2937");

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
