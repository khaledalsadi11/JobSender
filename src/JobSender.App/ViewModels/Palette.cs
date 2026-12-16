using Avalonia.Media;

namespace JobSender.App.ViewModels;

/// <summary>Brush palette shared by view-models (kept in sync with the colours in App.axaml).</summary>
public static class Palette
{
    public static readonly IBrush Cyan = Brush("#00E5FF");
    public static readonly IBrush Success = Brush("#39FF14");
    public static readonly IBrush Danger = Brush("#FF5C7A");
    public static readonly IBrush Warning = Brush("#FFB020");
    public static readonly IBrush Muted = Brush("#8FA9C4");
    public static readonly IBrush TextPrimary = Brush("#E8F4FF");

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
