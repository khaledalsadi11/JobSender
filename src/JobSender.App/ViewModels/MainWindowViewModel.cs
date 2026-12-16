using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using JobSender.App.Services;
using JobSender.Core.Services;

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

public sealed class NotificationItem : ViewModelBase
{
    private bool _isRead;

    public string Title { get; init; } = "";
    public string Message { get; init; } = "";
    public string TimeText { get; init; } = "";
    public IBrush DotBrush { get; init; } = Palette.Primary;

    public bool IsRead
    {
        get => _isRead;
        set
        {
            if (!SetProperty(ref _isRead, value)) return;
            OnPropertyChanged(nameof(IsUnread));
        }
    }

    public bool IsUnread => !IsRead;
}

public sealed class MainWindowViewModel : ViewModelBase
{
    private readonly AppServices _services = new();
    private readonly NavItem _settingsSection;
    private NavItem? _selectedSection;
    private string _profileName = "";
    private string _profileEmail = "";
    private string _planText = "";
    private bool _hasProfile;
    private Bitmap? _avatarImage;
    private bool _isEmailVerified;
    private int _unreadCount;

    public ObservableCollection<NavItem> Sections { get; } = new();
    public ObservableCollection<NotificationItem> Notifications { get; } = new();

    public string ProfileName { get => _profileName; private set => SetProperty(ref _profileName, value); }
    public string ProfileEmail { get => _profileEmail; private set => SetProperty(ref _profileEmail, value); }
    public string PlanText { get => _planText; private set => SetProperty(ref _planText, value); }
    public bool HasProfile { get => _hasProfile; private set => SetProperty(ref _hasProfile, value); }

    public Bitmap? AvatarImage
    {
        get => _avatarImage;
        private set
        {
            if (!SetProperty(ref _avatarImage, value)) return;
            OnPropertyChanged(nameof(HasAvatar));
            OnPropertyChanged(nameof(HasNoAvatar));
        }
    }

    public bool HasAvatar => AvatarImage != null;
    public bool HasNoAvatar => AvatarImage == null;
    public string Initials => MakeInitials(ProfileName);

    public bool IsEmailVerified
    {
        get => _isEmailVerified;
        private set
        {
            if (!SetProperty(ref _isEmailVerified, value)) return;
            OnPropertyChanged(nameof(IsEmailUnverified));
            OnPropertyChanged(nameof(VerificationBadgeText));
        }
    }

    public bool IsEmailUnverified => !IsEmailVerified;
    public string VerificationBadgeText => IsEmailVerified ? "Verified" : "Not verified";

    public int UnreadCount
    {
        get => _unreadCount;
        private set
        {
            if (!SetProperty(ref _unreadCount, value)) return;
            OnPropertyChanged(nameof(HasUnread));
            OnPropertyChanged(nameof(NotificationBadgeText));
        }
    }

    public bool HasUnread => UnreadCount > 0;
    public string NotificationBadgeText => UnreadCount > 99 ? "99+" : UnreadCount.ToString();
    public bool HasNotifications => Notifications.Count > 0;
    public bool HasNoNotifications => Notifications.Count == 0;

    public ICommand MarkNotificationsReadCommand { get; }
    public ICommand ClearNotificationsCommand { get; }
    public ICommand GoToSettingsCommand { get; }

    public AppServices Services => _services;

    public NavItem? NavigationSelection
    {
        get => SelectedSection == _settingsSection ? null : SelectedSection;
        set
        {
            if (value is not null) SelectedSection = value;
        }
    }

    public NavItem? SelectedSection
    {
        get => _selectedSection;
        set
        {
            if (!SetProperty(ref _selectedSection, value)) return;
            OnPropertyChanged(nameof(NavigationSelection));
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

        // Settings is reachable from the account card / profile controls, not the main navigation.
        _settingsSection = new NavItem("Settings", "M4,7 H9 M15,7 H20 M12,4 A3,3 0 1 1 11.99,4 M4,17 H11 M17,17 H20 M14,14 A3,3 0 1 1 13.99,14", settings);

        Sections.Add(new NavItem("Dashboard", "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z", dashboard));
        Sections.Add(new NavItem("Roles", "M3,8 H21 V20 H3 Z M8,8 V5 H16 V8 M3,13 H21", roles));
        Sections.Add(new NavItem("Send", "M21,3 L3,10.5 L10,13.5 L13,21 Z M10,13.5 L21,3", send));
        Sections.Add(new NavItem("History", "M12,3 A9,9 0 1 1 11.99,3 M12,7 V12 L15.5,14.5", history));

        MarkNotificationsReadCommand = new RelayCommand(MarkNotificationsRead);
        ClearNotificationsCommand = new RelayCommand(ClearNotifications);
        GoToSettingsCommand = new RelayCommand(() => GoTo<SettingsViewModel>());

        _services.SettingsChanged += OnSettingsChanged;
        _services.ProfileChanged += UpdateAvatar;
        _services.Notified += OnNotified;

        AddNotification("Welcome to KHD_JobSender", "Complete Settings, verify your sender email, then start sending tailored applications.", Palette.Primary);
        UpdateProfile();
        UpdateAvatar();
        SelectedSection = Sections[0];
    }

    private void OnSettingsChanged()
    {
        UpdateProfile();
        UpdateAvatar();
    }

    private void UpdateProfile()
    {
        var s = _services.Settings;
        bool configured = _services.IsConfigured;
        HasProfile = configured;
        ProfileName = string.IsNullOrWhiteSpace(s.FullName) ? "Not configured yet" : s.FullName;
        ProfileEmail = string.IsNullOrWhiteSpace(s.Email) ? "Open Settings to connect your email" : s.Email;
        IsEmailVerified = _services.IsEmailVerified;
        PlanText = configured
            ? $"{s.DailyLimit} sends/day  ·  {s.DelaySeconds}s delay"
            : "Email account not connected";
        OnPropertyChanged(nameof(Initials));
    }

    private void UpdateAvatar()
    {
        AvatarImage = LoadBitmap(AppPaths.AvatarFile);
        OnPropertyChanged(nameof(Initials));
    }

    private void OnNotified(string title, string message)
    {
        if (Dispatcher.UIThread.CheckAccess()) AddNotification(title, message, Palette.Primary);
        else Dispatcher.UIThread.Post(() => AddNotification(title, message, Palette.Primary));
    }

    private void AddNotification(string title, string message, IBrush dotBrush)
    {
        Notifications.Insert(0, new NotificationItem
        {
            Title = title,
            Message = message,
            TimeText = DateTime.Now.ToString("HH:mm"),
            DotBrush = dotBrush
        });
        while (Notifications.Count > 30) Notifications.RemoveAt(Notifications.Count - 1);
        UnreadCount = Notifications.Count(item => item.IsUnread);
        RaiseNotificationsState();
    }

    private void MarkNotificationsRead()
    {
        foreach (var item in Notifications) item.IsRead = true;
        UnreadCount = 0;
    }

    private void ClearNotifications()
    {
        Notifications.Clear();
        UnreadCount = 0;
        RaiseNotificationsState();
    }

    private void RaiseNotificationsState()
    {
        OnPropertyChanged(nameof(HasNotifications));
        OnPropertyChanged(nameof(HasNoNotifications));
    }

    public void GoTo<T>() where T : ViewModelBase
    {
        var section = Sections.FirstOrDefault(item => item.Content is T)
                      ?? (_settingsSection.Content is T ? _settingsSection : null);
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

    private static Bitmap? LoadBitmap(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }

    private static string MakeInitials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "JS";
        if (parts.Length == 1) return parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant();
        return (char.ToUpperInvariant(parts[0][0]).ToString() + char.ToUpperInvariant(parts[^1][0])).Trim();
    }
}
