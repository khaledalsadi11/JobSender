using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JobSender.App.ViewModels;

namespace JobSender.App.Views;

public partial class RolesView : UserControl
{
    public RolesView()
    {
        InitializeComponent();
        EnableSorting();
    }

    private async void BrowseCv_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not RolesViewModel vm) return;
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage == null) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose CV (PDF)",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("PDF document") { Patterns = new[] { "*.pdf" } } }
        });
        if (files.Count == 0) return;
        string? path = files[0].TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) vm.SetResumeFile(path);
    }
}
