using System.Collections.ObjectModel;
using Avalonia.Media;
using JobSender.App.Services;

namespace JobSender.App.ViewModels;

public sealed class NavItem
{
    private readonly string _iconData;
    private Geometry? _icon;

    public string Title { get; }
    /// <summary>Parsed lazily so view-models can be created without the UI platform (e.g. in tests).</summary>
    public Geometry Icon => _icon ??= Geometry.Parse(_iconData);
    public ViewModelBase Content { get; }

    public NavItem(string title, string icon, ViewModelBase content)
    {
        Title = title;
        _iconData = icon;
        Content = content;
    }
}

public sealed class MainWindowViewModel : ViewModelBase
{
    private readonly AppServices _services = new();
    private NavItem? _selectedSection;
    private string _profileName = "";
    private string _profileEmail = "";
    private string _planText = "";
    private bool _hasProfile;

    public ObservableCollection<NavItem> Sections { get; } = new();

    public string ProfileName { get => _profileName; private set => SetProperty(ref _profileName, value); }
    public string ProfileEmail { get => _profileEmail; private set => SetProperty(ref _profileEmail, value); }
    public string PlanText { get => _planText; private set => SetProperty(ref _planText, value); }
    public bool HasProfile { get => _hasProfile; private set => SetProperty(ref _hasProfile, value); }

    public AppServices Services => _services;

    public NavItem? SelectedSection
    {
        get => _selectedSection;
        set
        {
            if (!SetProperty(ref _selectedSection, value)) return;
            if (value?.Content is IRefreshable refreshable) refreshable.Refresh();
        }
    }

    public MainWindowViewModel()
    {
        var dashboard = new DashboardViewModel(this, _services);
        var roles = new RolesViewModel(this, _services);
        var send = new SendViewModel(this, _services);
        var history = new HistoryViewModel(this, _services);
        var settings = new SettingsViewModel(this, _services);

        Sections.Add(new NavItem("Dashboard", "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z", dashboard));
        Sections.Add(new NavItem("Roles", "M3,8 H21 V20 H3 Z M8,8 V5 H16 V8 M3,13 H21", roles));
        Sections.Add(new NavItem("Send", "M21,3 L3,10.5 L10,13.5 L13,21 Z M10,13.5 L21,3", send));
        Sections.Add(new NavItem("History", "M12,3 A9,9 0 1 1 11.99,3 M12,7 V12 L15.5,14.5", history));
        Sections.Add(new NavItem("Settings", "M4,7 H9 M15,7 H20 M12,4 A3,3 0 1 1 11.99,4 M4,17 H11 M17,17 H20 M14,14 A3,3 0 1 1 13.99,14", settings));

        _services.SettingsChanged += UpdateProfile;
        UpdateProfile();
        SelectedSection = Sections[0];
    }

    private void UpdateProfile()
    {
        var s = _services.Settings;
        bool configured = _services.IsConfigured;
        HasProfile = configured;
        ProfileName = string.IsNullOrWhiteSpace(s.FullName) ? "Not configured yet" : s.FullName;
        ProfileEmail = string.IsNullOrWhiteSpace(s.Email) ? "Open Settings to connect your email" : s.Email;
        PlanText = configured
            ? $"{s.DailyLimit} sends/day  ·  {s.DelaySeconds}s delay"
            : "Email account not connected";
    }

    public void GoTo<T>() where T : ViewModelBase
    {
        var section = Sections.FirstOrDefault(item => item.Content is T);
        if (section == null) return;
        if (ReferenceEquals(SelectedSection, section))
        {
            if (section.Content is IRefreshable refreshable) refreshable.Refresh();
        }
        else
        {
            SelectedSection = section;
        }
    }

    public void GoToSend(string roleFolderPath)
    {
        GoTo<SendViewModel>();
        if (SelectedSection?.Content is SendViewModel send) send.SelectRoleByFolder(roleFolderPath);
    }
}
