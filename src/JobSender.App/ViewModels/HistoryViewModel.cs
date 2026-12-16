using System.Collections.ObjectModel;
using System.Windows.Input;
using JobSender.App.Services;
using JobSender.Core.Models;

namespace JobSender.App.ViewModels;

public sealed class HistoryItemViewModel
{
    public string TimeText { get; init; } = "";
    public string Email { get; init; } = "";
    public string RoleTitle { get; init; } = "";
}

public sealed class HistoryViewModel : ViewModelBase, IRefreshable
{
    private readonly AppServices _services;
    private List<HistoryItemViewModel> _all = new();
    private string _searchText = "";
    private string _totalText = "0";
    private string _todayText = "0";
    private bool _isConfirmingClear;
    private string _statusMessage = "";

    public ObservableCollection<HistoryItemViewModel> Entries { get; } = new();

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value)) ApplyFilter();
        }
    }

    public string TotalText { get => _totalText; private set => SetProperty(ref _totalText, value); }
    public string TodayText { get => _todayText; private set => SetProperty(ref _todayText, value); }
    public bool IsConfirmingClear { get => _isConfirmingClear; private set => SetProperty(ref _isConfirmingClear, value); }
    public string StatusMessage { get => _statusMessage; private set { if (SetProperty(ref _statusMessage, value)) OnPropertyChanged(nameof(HasStatus)); } }
    public bool HasStatus => StatusMessage.Length > 0;
    public bool ShowEmpty => _all.Count == 0;
    public bool ShowNoMatches => _all.Count > 0 && Entries.Count == 0;
    public bool HasEntries => Entries.Count > 0;

    public ICommand CancelClearCommand { get; }
    public ICommand ConfirmClearCommand { get; }
    public ICommand AskClearCommand { get; }

    public HistoryViewModel(MainWindowViewModel shell, AppServices services)
    {
        _services = services;
        AskClearCommand = new RelayCommand(() => IsConfirmingClear = true);
        CancelClearCommand = new RelayCommand(() => IsConfirmingClear = false);
        ConfirmClearCommand = new RelayCommand(ClearHistory);
    }

    public void Refresh()
    {
        IsConfirmingClear = false;
        StatusMessage = "";
        var entries = _services.History.Load();
        _all = entries
            .OrderByDescending(entry => entry.Timestamp ?? DateTime.MinValue)
            .Select(entry => new HistoryItemViewModel
            {
                TimeText = entry.Timestamp?.ToString("yyyy-MM-dd  HH:mm") ?? "—",
                Email = entry.Email,
                RoleTitle = entry.RoleTitle
            })
            .ToList();
        TotalText = _all.Count.ToString();
        TodayText = _services.History.CountToday().ToString();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        string query = SearchText.Trim();
        var filtered = query.Length == 0
            ? _all
            : _all.Where(item =>
                item.Email.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.RoleTitle.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        Entries.Clear();
        foreach (var item in filtered) Entries.Add(item);
        Raise(nameof(ShowEmpty), nameof(ShowNoMatches), nameof(HasEntries));
    }

    private void ClearHistory()
    {
        try
        {
            _services.History.Clear();
            _services.NotifyHistoryChanged();
            Refresh();
            StatusMessage = "History cleared. All recipients are pending again.";
            _services.Notify("History cleared", "Your sending history was cleared and recipients are pending again.");
        }
        catch (Exception ex)
        {
            StatusMessage = "Could not clear history: " + ex.Message;
        }
    }
}
