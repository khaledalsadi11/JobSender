using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media;
using JobSender.App.Services;

namespace JobSender.App.ViewModels;

public sealed class ActivityItem
{
    public string Email { get; init; } = "";
    public string RoleTitle { get; init; } = "";
    public string TimeText { get; init; } = "";
}

public sealed class DashboardViewModel : ViewModelBase, IRefreshable
{
    private readonly MainWindowViewModel _shell;
    private readonly AppServices _services;

    private string _rolesCount = "0";
    private string _rolesSub = "application bundles";
    private string _recipientsTotal = "0";
    private string _recipientsSub = "0 pending";
    private string _sentToday = "0";
    private string _sentTodaySub = "of 0 daily limit";
    private string _sentTotal = "0";
    private string _todayText = "";
    private double _todayPercent;
    private bool _showSetupBanner;
    private string _setupBannerText = "";
    private bool _hasLoadWarning;
    private string _loadWarning = "";
    private bool _hasRecent;
    private bool _isConfigured;

    public string RolesCount { get => _rolesCount; private set => SetProperty(ref _rolesCount, value); }
    public string RolesSub { get => _rolesSub; private set => SetProperty(ref _rolesSub, value); }
    public string RecipientsTotal { get => _recipientsTotal; private set => SetProperty(ref _recipientsTotal, value); }
    public string RecipientsSub { get => _recipientsSub; private set => SetProperty(ref _recipientsSub, value); }
    public string SentToday { get => _sentToday; private set => SetProperty(ref _sentToday, value); }
    public string SentTodaySub { get => _sentTodaySub; private set => SetProperty(ref _sentTodaySub, value); }
    public string SentTotal { get => _sentTotal; private set => SetProperty(ref _sentTotal, value); }
    public string TodayText { get => _todayText; private set => SetProperty(ref _todayText, value); }
    public double TodayPercent { get => _todayPercent; private set => SetProperty(ref _todayPercent, value); }
    public bool ShowSetupBanner { get => _showSetupBanner; private set => SetProperty(ref _showSetupBanner, value); }
    public string SetupBannerText { get => _setupBannerText; private set => SetProperty(ref _setupBannerText, value); }
    public bool HasLoadWarning { get => _hasLoadWarning; private set => SetProperty(ref _hasLoadWarning, value); }
    public string LoadWarning { get => _loadWarning; private set => SetProperty(ref _loadWarning, value); }
    public bool HasRecent { get => _hasRecent; private set => SetProperty(ref _hasRecent, value); }
    public bool IsConfigured { get => _isConfigured; private set => SetProperty(ref _isConfigured, value); }

    public ObservableCollection<ActivityItem> RecentActivity { get; } = new();

    public string SetupActionLabel => SetupAction == ManageRolesCommand ? "Open Roles" : "Open Settings";
    public ICommand? SetupAction { get; private set; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand ManageRolesCommand { get; }
    public ICommand StartSendingCommand { get; }

    public DashboardViewModel(MainWindowViewModel shell, AppServices services)
    {
        _shell = shell;
        _services = services;
        OpenSettingsCommand = new RelayCommand(() => _shell.GoTo<SettingsViewModel>());
        ManageRolesCommand = new RelayCommand(() => _shell.GoTo<RolesViewModel>());
        StartSendingCommand = new RelayCommand(() => _shell.GoTo<SendViewModel>());
    }

    public void Refresh()
    {
        var settings = _services.Settings;
        var load = _services.Roles.LoadAll(_services.RolesFolder, settings.FullName);
        var sent = _services.History.SentEmails();
        var entries = _services.History.Load();
        int sentToday = _services.History.CountToday();
        int totalRecipients = load.Roles.Sum(role => role.Recipients.Count);
        int pending = load.Roles.Sum(role => role.Recipients.Count(email => !sent.Contains(email)));
        int limit = Math.Max(1, settings.DailyLimit);

        RolesCount = load.Roles.Count.ToString();
        RolesSub = load.Roles.Count == 1 ? "application bundle" : "application bundles";
        RecipientsTotal = totalRecipients.ToString();
        RecipientsSub = $"{pending} still pending";
        SentToday = sentToday.ToString();
        SentTodaySub = $"of {limit} daily limit";
        SentTotal = entries.Count.ToString();
        TodayPercent = Math.Min(100, sentToday * 100.0 / limit);
        TodayText = $"{sentToday} of {limit} emails used today  ·  {Math.Max(0, limit - sentToday)} remaining";
        IsConfigured = _services.IsConfigured;

        if (load.Errors.Count > 0)
        {
            HasLoadWarning = true;
            LoadWarning = $"{load.Errors.Count} role folder(s) could not be loaded: " + string.Join(" | ", load.Errors.Take(3));
        }
        else
        {
            HasLoadWarning = false;
            LoadWarning = "";
        }

        (SetupBannerText, SetupAction) = BuildSetupHint(settings, load.Roles.Count);
        OnPropertyChanged(nameof(SetupAction));
        OnPropertyChanged(nameof(SetupActionLabel));
        ShowSetupBanner = SetupBannerText.Length > 0;

        RecentActivity.Clear();
        foreach (var entry in entries.OrderByDescending(item => item.Timestamp ?? DateTime.MinValue).Take(7))
        {
            RecentActivity.Add(new ActivityItem
            {
                Email = entry.Email,
                RoleTitle = entry.RoleTitle,
                TimeText = entry.Timestamp == null ? "—" : FormatTime(entry.Timestamp.Value)
            });
        }
        HasRecent = RecentActivity.Count > 0;
    }

    private (string Text, ICommand? Action) BuildSetupHint(JobSender.Core.Models.AppSettings settings, int roleCount)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(settings.FullName)) missing.Add("your full name");
        if (string.IsNullOrWhiteSpace(settings.Email)) missing.Add("your sender email");
        if (!JobSender.Core.Services.SecretStore.HasSecret && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GMAIL_APP_PASSWORD")))
            missing.Add("your SMTP app password");
        if (!string.IsNullOrWhiteSpace(settings.Email) && !_services.IsEmailVerified)
            missing.Add("email verification (send the code in Settings and enter it)");
        if (missing.Count > 0)
            return ("Finish setup first — add " + string.Join(", ", missing) + " in Settings.", OpenSettingsCommand);
        if (roleCount == 0)
            return ("No roles yet — open Roles and create your first application bundle.", ManageRolesCommand);
        return ("", null);
    }

    private static string FormatTime(DateTime timestamp)
    {
        if (timestamp.Date == DateTime.Today) return $"Today {timestamp:HH:mm}";
        if (timestamp.Date == DateTime.Today.AddDays(-1)) return $"Yesterday {timestamp:HH:mm}";
        return timestamp.ToString("yyyy-MM-dd HH:mm");
    }
}
