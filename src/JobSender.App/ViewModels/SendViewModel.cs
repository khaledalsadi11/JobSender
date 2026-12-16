using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using JobSender.App.Services;
using JobSender.Core.Models;
using JobSender.Core.Services;

namespace JobSender.App.ViewModels;

public sealed class RoleOption
{
    public JobRole Role { get; }
    public string Display { get; }
    public RoleOption(JobRole role, int pending)
    {
        Role = role;
        Display = $"{role.Title}   ·   {pending} pending / {role.Recipients.Count} total";
    }
}

public sealed class RecipientItemViewModel : ViewModelBase
{
    public string Email { get; }
    private bool _isSelected;
    private bool _canSelect;
    private bool _isContacted;

    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
    public bool CanSelect { get => _canSelect; private set => SetProperty(ref _canSelect, value); }
    public bool IsContacted
    {
        get => _isContacted;
        private set
        {
            if (!SetProperty(ref _isContacted, value)) return;
            OnPropertyChanged(nameof(IsPending));
        }
    }
    public bool IsPending => !IsContacted;

    public RecipientItemViewModel(string email, bool contacted)
    {
        Email = email;
        _isContacted = contacted;
        _canSelect = !contacted;
        _isSelected = !contacted;
    }

    public void MarkSent()
    {
        IsContacted = true;
        CanSelect = false;
        IsSelected = false;
    }

    public void MarkContacted()
    {
        IsContacted = true;
        CanSelect = false;
        IsSelected = false;
    }
}

public sealed class LogEntryViewModel
{
    public string Time { get; init; } = "";
    public string Email { get; init; } = "";
    public string StatusText { get; init; } = "";
    public string Message { get; init; } = "";
    public IBrush StatusBrush { get; init; } = Palette.Muted;
}

public sealed class SendViewModel : ViewModelBase, IRefreshable
{
    private readonly MainWindowViewModel _shell;
    private readonly AppServices _services;

    private RoleOption? _selectedRoleOption;
    private bool _isConfirming;
    private bool _isSending;
    private double _progress;
    private string _progressText = "";
    private string _resultMessage = "";
    private string _resultDetails = "";
    private IBrush _resultBrush = Palette.TextPrimary;

    private int _pendingCount;
    private int _contactedCount;
    private int _selectedCount;
    private int _dailyRemaining;
    private int _dailyLimit;
    private int _processed;
    private int _total;
    private CancellationTokenSource? _cts;

    public ObservableCollection<RoleOption> RoleOptions { get; } = new();
    public ObservableCollection<RecipientItemViewModel> Recipients { get; } = new();
    public ObservableCollection<LogEntryViewModel> Logs { get; } = new();

    public RoleOption? SelectedRoleOption
    {
        get => _selectedRoleOption;
        set
        {
            var previous = _selectedRoleOption;
            if (!SetProperty(ref _selectedRoleOption, value)) return;
            if (previous != null && value != null &&
                !string.Equals(previous.Role.FolderPath, value.Role.FolderPath, StringComparison.OrdinalIgnoreCase))
                ResetRunState();
            RebuildRecipients();
            Recalculate();
        }
    }

    public bool IsConfirming { get => _isConfirming; private set => SetProperty(ref _isConfirming, value); }
    public bool IsSending
    {
        get => _isSending;
        private set
        {
            if (!SetProperty(ref _isSending, value)) return;
            Raise(nameof(IsIdle), nameof(CanReview), nameof(ReviewButtonText));
        }
    }
    public bool IsIdle => !IsSending;
    public double Progress { get => _progress; private set => SetProperty(ref _progress, value); }
    public string ProgressText { get => _progressText; private set => SetProperty(ref _progressText, value); }
    public string ResultMessage { get => _resultMessage; private set { if (SetProperty(ref _resultMessage, value)) OnPropertyChanged(nameof(HasResult)); } }
    public string ResultDetails { get => _resultDetails; private set { if (SetProperty(ref _resultDetails, value)) OnPropertyChanged(nameof(HasResultDetails)); } }
    public bool HasResult => ResultMessage.Length > 0;
    public bool HasResultDetails => ResultDetails.Length > 0;
    public IBrush ResultBrush { get => _resultBrush; private set => SetProperty(ref _resultBrush, value); }
    public bool HasLog => Logs.Count > 0;

    public int PendingCount => _pendingCount;
    public int ContactedCount => _contactedCount;
    public int SelectedCount => _selectedCount;
    public int DailyRemaining => _dailyRemaining;
    public int DailyLimit => _dailyLimit;

    public bool IsRoleSelected => SelectedRoleOption != null;
    public bool HasNoRoles => RoleOptions.Count == 0;
    public bool HasRecipients => Recipients.Count > 0;
    public bool HasNoRecipients => IsRoleSelected && Recipients.Count == 0;
    public string SelectedSummaryText => SelectedRoleOption == null ? "" : $"{SelectedCount} of {PendingCount} pending recipients selected";
    public string CountsSummaryText => $"{Recipients.Count} recipients  ·  {PendingCount} pending  ·  {ContactedCount} contacted";
    public string DailyRemainingText => $"{DailyRemaining} of {DailyLimit} sends left today";
    public string DelayText => $"{_services.Settings.DelaySeconds}s delay between emails";

    public bool ExceedsLimit => SelectedCount > DailyRemaining;
    public bool HasLimitWarning => SelectedRoleOption != null && ExceedsLimit;
    public string LimitWarningText
    {
        get
        {
            if (SelectedRoleOption == null || !ExceedsLimit) return "";
            return DailyRemaining == 0
                ? $"Daily limit reached ({DailyLimit}/day). Raise it in Settings or continue tomorrow."
                : $"Only {DailyRemaining} send(s) left today. {SelectedCount - DailyRemaining} selected recipient(s) will be skipped.";
        }
    }

    public string ConfigWarning
    {
        get
        {
            var s = _services.Settings;
            if (string.IsNullOrWhiteSpace(s.Email)) return "Add your sender email in Settings before sending.";
            if (string.IsNullOrWhiteSpace(s.SmtpHost)) return "Set your SMTP server in Settings before sending.";
            if (!SecretStore.HasSecret && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GMAIL_APP_PASSWORD")))
                return "Save your SMTP app password in Settings before sending.";
            if (!_services.IsEmailVerified)
                return "Verify your sender email in Settings before sending — send the code and enter it to unlock sending.";
            return "";
        }
    }
    public bool HasConfigWarning => ConfigWarning.Length > 0;

    public bool CanReview => !IsSending && SelectedRoleOption != null && SelectedCount > 0 && DailyRemaining > 0 && !HasConfigWarning;

    public string ReviewButtonText
    {
        get
        {
            if (SelectedRoleOption == null || SelectedCount == 0) return "Review & send";
            int count = ExceedsLimit ? DailyRemaining : SelectedCount;
            return count <= 0 ? "Daily limit reached" : $"Review & send {count} application{(count == 1 ? "" : "s")}";
        }
    }

    public string ConfirmText
    {
        get
        {
            if (SelectedRoleOption == null) return "";
            int count = Math.Min(SelectedCount, DailyRemaining);
            string email = string.IsNullOrWhiteSpace(_services.Settings.Email) ? "your account" : _services.Settings.Email;
            string extra = SelectedCount > DailyRemaining && DailyRemaining > 0 ? $" Only {DailyRemaining} will be sent now because of your daily limit." : "";
            return $"You are about to send {count} individual email(s) from {email} as \"{_services.Settings.FullName}\", each with your CV attached ({SelectedRoleOption.Role.ResumeFileName}).{extra} This cannot be undone.";
        }
    }

    public ICommand ReviewCommand { get; }
    public ICommand CancelConfirmCommand { get; }
    public ICommand ConfirmSendCommand { get; }
    public ICommand CancelSendCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand ClearSelectionCommand { get; }
    public ICommand OpenSettingsCommand { get; }

    public SendViewModel(MainWindowViewModel shell, AppServices services)
    {
        _shell = shell;
        _services = services;
        ReviewCommand = new RelayCommand(() =>
        {
            if (CanReview) IsConfirming = true;
        });
        CancelConfirmCommand = new RelayCommand(() => IsConfirming = false);
        ConfirmSendCommand = new AsyncRelayCommand(ConfirmSendAsync);
        CancelSendCommand = new RelayCommand(CancelSend);
        SelectAllCommand = new RelayCommand(() =>
        {
            foreach (var item in Recipients.Where(item => item.CanSelect && !item.IsContacted)) item.IsSelected = true;
        });
        ClearSelectionCommand = new RelayCommand(() =>
        {
            foreach (var item in Recipients.Where(item => item.IsSelected)) item.IsSelected = false;
        });
        OpenSettingsCommand = new RelayCommand(() => _shell.GoTo<SettingsViewModel>());
    }

    public void Refresh()
    {
        if (IsSending) return;
        ResetRunState();
        ReloadRoleOptions(SelectedRoleOption?.Role.FolderPath);
    }

    private void ReloadRoleOptions(string? keepFolder)
    {
        SelectedRoleOption = null;
        RoleOptions.Clear();
        var load = _services.Roles.LoadAll(_services.RolesFolder, _services.Settings.FullName);
        var sent = _services.History.SentEmails();
        foreach (var role in load.Roles)
            RoleOptions.Add(new RoleOption(role, role.Recipients.Count(email => !sent.Contains(email))));
        OnPropertyChanged(nameof(HasNoRoles));

        RoleOption? target = null;
        if (!string.IsNullOrEmpty(keepFolder))
            target = RoleOptions.FirstOrDefault(option => string.Equals(option.Role.FolderPath, keepFolder, StringComparison.OrdinalIgnoreCase));
        target ??= RoleOptions.FirstOrDefault();
        SelectedRoleOption = target;
        if (target == null)
        {
            RebuildRecipients();
            Recalculate();
        }
    }

    public void SelectRoleByFolder(string folderPath)
    {
        var target = RoleOptions.FirstOrDefault(option =>
            string.Equals(option.Role.FolderPath, folderPath, StringComparison.OrdinalIgnoreCase));
        if (target != null) SelectedRoleOption = target;
    }

    private void RebuildRecipients()
    {
        Recipients.Clear();
        if (SelectedRoleOption != null)
        {
            var sent = _services.History.SentEmails();
            foreach (string email in SelectedRoleOption.Role.Recipients)
            {
                var item = new RecipientItemViewModel(email, sent.Contains(email));
                item.PropertyChanged += OnRecipientChanged;
                Recipients.Add(item);
            }
        }
        OnPropertyChanged(nameof(HasRecipients));
        OnPropertyChanged(nameof(HasNoRecipients));
        Recalculate();
    }

    private void OnRecipientChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RecipientItemViewModel.IsSelected) or nameof(RecipientItemViewModel.CanSelect) or nameof(RecipientItemViewModel.IsContacted))
            Recalculate();
    }

    private void ResetRunState()
    {
        if (IsSending) return;
        Logs.Clear();
        OnPropertyChanged(nameof(HasLog));
        ResultMessage = "";
        ResultDetails = "";
        ResultBrush = Palette.TextPrimary;
        IsConfirming = false;
        Progress = 0;
        ProgressText = "";
        _processed = 0;
    }

    private void Recalculate()
    {
        _pendingCount = Recipients.Count(item => !item.IsContacted);
        _contactedCount = Recipients.Count(item => item.IsContacted);
        _selectedCount = Recipients.Count(item => item.IsSelected && !item.IsContacted);
        var settings = _services.Settings;
        _dailyLimit = settings.DailyLimit;
        _dailyRemaining = Math.Max(0, _dailyLimit - _services.History.CountToday());
        RaiseState();
    }

    private void RaiseState()
    {
        Raise(nameof(PendingCount), nameof(ContactedCount), nameof(SelectedCount), nameof(SelectedSummaryText),
            nameof(CountsSummaryText), nameof(DailyRemaining), nameof(DailyLimit), nameof(DailyRemainingText),
            nameof(DelayText), nameof(ExceedsLimit), nameof(HasLimitWarning), nameof(LimitWarningText),
            nameof(ConfigWarning), nameof(HasConfigWarning), nameof(CanReview), nameof(ReviewButtonText),
            nameof(ConfirmText), nameof(IsRoleSelected), nameof(HasNoRoles), nameof(IsIdle), nameof(HasRecipients),
            nameof(HasNoRecipients));
    }

    private async Task ConfirmSendAsync()
    {
        if (IsSending || SelectedRoleOption == null) return;
        var role = SelectedRoleOption.Role;
        var settings = _services.Settings;
        string? password = _services.GetPassword();
        if (string.IsNullOrEmpty(password)) password = Environment.GetEnvironmentVariable("GMAIL_APP_PASSWORD") ?? "";
        var emails = Recipients.Where(item => item.IsSelected && item.CanSelect && !item.IsContacted)
            .Select(item => item.Email).ToList();
        if (emails.Count == 0) return;

        IsConfirming = false;
        IsSending = true;
        Logs.Clear();
        OnPropertyChanged(nameof(HasLog));
        ResultMessage = "";
        ResultDetails = "";
        ResultBrush = Palette.TextPrimary;
        Progress = 0;
        ProgressText = "Connecting…";
        _processed = 0;
        _total = emails.Count;
        _cts = new CancellationTokenSource();

        SendSummary? summary = null;
        string? unexpected = null;
        try
        {
            summary = await _services.Sender.SendAsync(role, settings, password, emails, HandleEvent, _cts.Token);
        }
        catch (Exception ex)
        {
            unexpected = ex.Message;
        }
        finally
        {
            IsSending = false;
            _cts.Dispose();
            _cts = null;
        }

        if (summary != null)
        {
            var parts = new List<string> { $"Sent {summary.Sent}" };
            if (summary.Failed > 0) parts.Add($"failed {summary.Failed}");
            if (summary.Skipped > 0) parts.Add($"skipped {summary.Skipped}");
            ResultMessage = summary.FatalError ?? (summary.Cancelled ? "Stopped by you" : "Send finished");
            ResultDetails = string.Join("  ·  ", parts) + (summary.Cancelled ? "  ·  remaining recipients were cancelled" : "");
            ResultBrush = summary.FatalError != null ? Palette.Danger : summary.Cancelled || summary.Failed > 0 ? Palette.Warning : Palette.Success;
            ProgressText = summary.Cancelled ? "Cancelled" : "Finished";
            if (summary.Sent > 0) _services.NotifyHistoryChanged();
            _services.Notify(summary.FatalError != null ? "Sending stopped" : "Send finished",
                summary.FatalError ?? (summary.Cancelled ? $"Stopped by you · sent {summary.Sent}, failed {summary.Failed}, skipped {summary.Skipped}."
                                                         : $"Sent {summary.Sent} application(s) · failed {summary.Failed}, skipped {summary.Skipped}."));
            ReloadRoleOptions(role.FolderPath);
        }
        else
        {
            ResultMessage = "Send failed";
            ResultDetails = unexpected ?? "Unknown error";
            ResultBrush = Palette.Danger;
            ProgressText = "";
        }
    }

    private void HandleEvent(SendEvent e)
    {
        if (Dispatcher.UIThread.CheckAccess()) OnSendEvent(e);
        else Dispatcher.UIThread.Post(() => OnSendEvent(e));
    }

    private void OnSendEvent(SendEvent e)
    {
        var item = Recipients.FirstOrDefault(r => string.Equals(r.Email, e.Email, StringComparison.OrdinalIgnoreCase));
        switch (e.Outcome)
        {
            case SendOutcome.Sent:
                item?.MarkSent();
                break;
            case SendOutcome.Failed:
                if (item != null) item.IsSelected = false;
                break;
            case SendOutcome.Skipped when item != null && e.Message == "Already contacted previously":
                item.MarkContacted();
                break;
        }

        var (text, brush) = e.Outcome switch
        {
            SendOutcome.Sent => ("SENT", Palette.Success),
            SendOutcome.Failed => ("FAILED", Palette.Danger),
            SendOutcome.Skipped => ("SKIPPED", Palette.Warning),
            _ => ("STOPPED", Palette.Danger)
        };
        Logs.Add(new LogEntryViewModel
        {
            Time = DateTime.Now.ToString("HH:mm:ss"),
            Email = e.Email,
            StatusText = text,
            StatusBrush = brush,
            Message = e.Message
        });
        OnPropertyChanged(nameof(HasLog));

        if (e.Index > 0)
        {
            _processed = Math.Max(_processed, e.Index);
            Progress = _total == 0 ? 0 : Math.Min(100, _processed * 100.0 / _total);
            ProgressText = $"{Math.Min(_processed, _total)} / {_total}";
        }
    }

    private void CancelSend()
    {
        if (_cts == null) return;
        _cts.Cancel();
        ProgressText = "Stopping after current email…";
    }
}
