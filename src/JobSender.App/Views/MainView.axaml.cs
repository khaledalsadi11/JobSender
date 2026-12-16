using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using JobSender.App.ViewModels;

namespace JobSender.App.Views;

public partial class MainView : UserControl
{
    private bool? _compact;

    public MainView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateLayoutMode();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateLayoutMode();
    }

    private void OnProfileTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm) vm.GoTo<SettingsViewModel>();
    }

    /// <summary>Switches between the desktop sidebar and the compact top navigation bar.</summary>
    private void UpdateLayoutMode()
    {
        bool compact = Bounds.Width > 0 && Bounds.Width < 900;
        if (_compact == compact) return;
        _compact = compact;

        Sidebar.IsVisible = !compact;
        MobileTopBar.IsVisible = compact;
        if (compact)
        {
            RootGrid.ColumnDefinitions = new ColumnDefinitions("*");
            Grid.SetColumn(MobileTopBar, 0);
            Grid.SetColumn(ContentGrid, 0);
            Grid.SetRow(ContentGrid, 1);
            Grid.SetRowSpan(ContentGrid, 1);
        }
        else
        {
            RootGrid.ColumnDefinitions = new ColumnDefinitions("246,*");
            Grid.SetColumn(MobileTopBar, 1);
            Grid.SetColumn(ContentGrid, 1);
            Grid.SetRow(ContentGrid, 0);
            Grid.SetRowSpan(ContentGrid, 2);
        }
    }
}
