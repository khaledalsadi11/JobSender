using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JobSender.App.ViewModels;

namespace JobSender.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    private async void BrowseFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel vm) return;
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage == null) return;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose the roles folder",
            AllowMultiple = false
        });
        if (folders.Count == 0) return;
        string? path = folders[0].TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) vm.SetRolesFolder(path);
    }
}
