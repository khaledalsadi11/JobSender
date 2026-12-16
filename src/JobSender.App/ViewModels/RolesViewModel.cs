using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using Avalonia.Media;
using JobSender.App.Services;
using JobSender.Core.Models;
using JobSender.Core.Services;

namespace JobSender.App.ViewModels;

public sealed class RoleItemViewModel
{
    public JobRole Role { get; }
    public int PendingCount { get; }
    public string Title => Role.Title;
    public string FolderPath => Role.FolderPath;
    public string Subtitle => $"{Role.Recipients.Count} recipients  ·  {PendingCount} pending";

    public RoleItemViewModel(JobRole role, int pendingCount, Action<RoleItemViewModel>? delete = null)
    {
        Role = role;
        PendingCount = pendingCount;
        DeleteCommand = new RelayCommand(() => delete?.Invoke(this));
    }

    public ICommand DeleteCommand { get; }
}

public sealed class RolesViewModel : ViewModelBase, IRefreshable
{
    private readonly MainWindowViewModel _shell;
    private readonly AppServices _services;

    private List<RoleItemViewModel> _allRoles = new();
    private RoleItemViewModel? _selectedRole;
    private string _searchText = "";
    private bool _isEditing;
    private string _editorHeading = "New role";
    private string? _editingFolder;
    private string? _newResumeSourcePath;

    private string _editTitle = "";
    private string _editSubject = "";
    private string _editLetter = "";
    private string _editRecipientsText = "";
    private string _editResumePath = "";
    private string _formMessage = "";
    private bool _formIsError;

    private string _statusMessage = "";
    private bool _statusIsError;
    private RoleItemViewModel? _pendingDelete;
    private bool _hasLoadErrors;
    private string _loadErrorsText = "";

    public ObservableCollection<RoleItemViewModel> Roles { get; } = new();

    public RoleItemViewModel? SelectedRole
    {
        get => _selectedRole;
        set
        {
            if (!SetProperty(ref _selectedRole, value)) return;
            PendingDelete = null;
            StatusMessage = "";
            RaiseDetails();
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value)) ApplyFilter(SelectedRole?.FolderPath);
        }
    }

    public bool IsEditing
    {
        get => _isEditing;
        private set
        {
            if (!SetProperty(ref _isEditing, value)) return;
            Raise(nameof(ShowDetails), nameof(ShowEmpty), nameof(IsNotEditing));
        }
    }

    public bool IsNotEditing => !IsEditing;
    public bool HasSelection => SelectedRole != null;
    public bool HasNoRoles => Roles.Count == 0;
    public bool HasFormMessage => FormMessage.Length > 0;
    public bool ShowDetails => !IsEditing && SelectedRole != null;
    public bool ShowEmpty => !IsEditing && SelectedRole == null;

    public string SelectedTitle => SelectedRole?.Role.Title ?? "";
    public string SelectedSubject => SelectedRole?.Role.Subject ?? "";
    public string SelectedLetter => SelectedRole?.Role.Letter ?? "";
    public string SelectedResumeName => SelectedRole?.Role.ResumeFileName ?? "";
    public string SelectedResumePath => SelectedRole?.Role.ResumePath ?? "";
    public IReadOnlyList<string> SelectedRecipientList => SelectedRole?.Role.Recipients ?? Array.Empty<string>();
    public string SelectedMeta
    {
        get
        {
            if (SelectedRole == null) return "";
            int total = SelectedRole.Role.Recipients.Count;
            int pending = SelectedRole.PendingCount;
            return $"{total} recipients  ·  {pending} pending  ·  CV: {SelectedRole.Role.ResumeFileName}";
        }
    }
    public string SelectedPendingText => SelectedRole == null ? "" : $"{SelectedRole.PendingCount} of {SelectedRole.Role.Recipients.Count} pending";

    public string EditorHeading { get => _editorHeading; private set => SetProperty(ref _editorHeading, value); }
    public string EditTitle { get => _editTitle; set => SetProperty(ref _editTitle, value); }
    public string EditSubject { get => _editSubject; set => SetProperty(ref _editSubject, value); }
    public string EditLetter { get => _editLetter; set => SetProperty(ref _editLetter, value); }
    public string EditRecipientsText { get => _editRecipientsText; set => SetProperty(ref _editRecipientsText, value); }
    public string EditResumePath { get => _editResumePath; set => SetProperty(ref _editResumePath, value); }
    public string FormMessage
    {
        get => _formMessage;
        private set
        {
            if (!SetProperty(ref _formMessage, value)) return;
            OnPropertyChanged(nameof(FormMessageBrush));
            OnPropertyChanged(nameof(HasFormMessage));
        }
    }
    public bool FormIsError { get => _formIsError; private set { if (SetProperty(ref _formIsError, value)) OnPropertyChanged(nameof(FormMessageBrush)); } }
    public IBrush FormMessageBrush => FormIsError ? Palette.Danger : Palette.Success;

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (!SetProperty(ref _statusMessage, value)) return;
            OnPropertyChanged(nameof(HasStatusMessage));
            OnPropertyChanged(nameof(StatusBrush));
        }
    }
    public bool HasStatusMessage => StatusMessage.Length > 0;
    public bool StatusIsError { get => _statusIsError; private set { if (SetProperty(ref _statusIsError, value)) OnPropertyChanged(nameof(StatusBrush)); } }
    public IBrush StatusBrush => StatusIsError ? Palette.Danger : Palette.Success;

    public RoleItemViewModel? PendingDelete
    {
        get => _pendingDelete;
        private set { if (SetProperty(ref _pendingDelete, value)) OnPropertyChanged(nameof(IsConfirmingDelete)); }
    }
    public bool IsConfirmingDelete => PendingDelete != null;
    public bool HasLoadErrors { get => _hasLoadErrors; private set => SetProperty(ref _hasLoadErrors, value); }
    public string LoadErrorsText { get => _loadErrorsText; private set => SetProperty(ref _loadErrorsText, value); }

    public ICommand AddCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand CancelEditCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand ConfirmDeleteCommand { get; }
    public ICommand CancelDeleteCommand { get; }
    public ICommand PreviewCommand { get; }
    public ICommand OpenPreviewsCommand { get; }
    public ICommand ViewResumeCommand { get; }
    public ICommand ShowResumeFolderCommand { get; }
    public ICommand TestSendCommand { get; }
    public ICommand SendCommand { get; }

    public RolesViewModel(MainWindowViewModel shell, AppServices services)
    {
        _shell = shell;
        _services = services;

        AddCommand = new RelayCommand(StartAdd);
        EditCommand = new RelayCommand(StartEdit);
        CancelEditCommand = new RelayCommand(CancelEdit);
        SaveCommand = new RelayCommand(Save);
        ConfirmDeleteCommand = new RelayCommand(ConfirmDelete);
        CancelDeleteCommand = new RelayCommand(() => PendingDelete = null);
        PreviewCommand = new RelayCommand(Preview);
        OpenPreviewsCommand = new RelayCommand(OpenPreviews);
        ViewResumeCommand = new RelayCommand(ViewResume);
        ShowResumeFolderCommand = new RelayCommand(ShowResumeInFolder);
        TestSendCommand = new AsyncRelayCommand(TestSendAsync);
        SendCommand = new RelayCommand(() =>
        {
            if (SelectedRole != null) _shell.GoToSend(SelectedRole.FolderPath);
        });
    }

    private void SetStatus(string message, bool isError = false)
    {
        StatusIsError = isError;
        StatusMessage = message;
    }

    public void Refresh()
    {
        if (IsEditing) CancelEdit();
        StatusMessage = "";
        PendingDelete = null;
        ReloadRoles(SelectedRole?.FolderPath);
    }

    private void ReloadRoles(string? selectFolder)
    {
        var load = _services.Roles.LoadAll(_services.RolesFolder, _services.Settings.FullName);
        var sent = _services.History.SentEmails();
        _allRoles = load.Roles
            .Select(role => new RoleItemViewModel(role, role.Recipients.Count(email => !sent.Contains(email)), item => PendingDelete = item))
            .ToList();
        HasLoadErrors = load.Errors.Count > 0;
        LoadErrorsText = load.Errors.Count == 0
            ? ""
            : "Some folders could not be loaded: " + string.Join("  |  ", load.Errors.Take(4));
        ApplyFilter(selectFolder);
    }

    private void ApplyFilter(string? preferredFolder)
    {
        string query = SearchText.Trim();
        var filtered = query.Length == 0
            ? _allRoles
            : _allRoles.Where(role =>
                role.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                role.Role.FolderName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        Roles.Clear();
        foreach (var item in filtered) Roles.Add(item);
        OnPropertyChanged(nameof(HasNoRoles));

        RoleItemViewModel? target = null;
        if (!string.IsNullOrEmpty(preferredFolder))
            target = filtered.FirstOrDefault(item => string.Equals(item.FolderPath, preferredFolder, StringComparison.OrdinalIgnoreCase));
        target ??= filtered.FirstOrDefault();
        SelectedRole = target;
    }

    public void MoveRole(RoleItemViewModel item, int slot)
    {
        int from = Roles.IndexOf(item);
        if (IsEditing || IsConfirmingDelete || from < 0 || slot < 0 || slot > Roles.Count) return;
        int to = slot > from ? slot - 1 : slot;
        if (to == from) return;

        // Move only visible matches, preserving hidden rows in their original slots.
        var visible = Roles.ToList();
        visible.RemoveAt(from);
        visible.Insert(to, item);
        var matches = Roles.ToHashSet();
        int i = 0;
        var ordered = _allRoles.Select(row => matches.Contains(row) ? visible[i++] : row).ToList();
        try
        {
            _services.Roles.SaveOrder(_services.RolesFolder, ordered.Select(row => row.Role.FolderName));
        }
        catch (Exception ex)
        {
            SetStatus("Could not save role order: " + ex.Message, isError: true);
            return;
        }
        var selection = SelectedRole;
        _allRoles = ordered;
        Roles.Move(from, to);
        SelectedRole = selection;
    }

    private void RaiseDetails()
    {
        Raise(nameof(HasSelection), nameof(ShowDetails), nameof(ShowEmpty), nameof(SelectedTitle), nameof(SelectedSubject),
            nameof(SelectedLetter), nameof(SelectedResumeName), nameof(SelectedResumePath), nameof(SelectedRecipientList),
            nameof(SelectedMeta), nameof(SelectedPendingText));
    }

    // ---------------- Editor ----------------

    private void StartAdd()
    {
        _editingFolder = null;
        _newResumeSourcePath = null;
        EditorHeading = "New role";
        EditTitle = "";
        EditSubject = "";
        EditLetter = "";
        EditRecipientsText = "";
        EditResumePath = "";
        FormMessage = "";
        StatusMessage = "";
        PendingDelete = null;
        IsEditing = true;
    }

    private void StartEdit()
    {
        if (SelectedRole == null) return;
        var role = SelectedRole.Role;
        _editingFolder = role.FolderPath;
        _newResumeSourcePath = null;
        EditorHeading = "Edit role";
        EditTitle = role.Title;
        EditSubject = role.Subject;
        EditLetter = role.Letter;
        EditRecipientsText = string.Join(Environment.NewLine, role.Recipients);
        EditResumePath = role.ResumeFileName;
        FormMessage = "";
        StatusMessage = "";
        PendingDelete = null;
        IsEditing = true;
    }

    private void CancelEdit()
    {
        IsEditing = false;
        _editingFolder = null;
        _newResumeSourcePath = null;
        FormMessage = "";
    }

    /// <summary>Called by the view after the file picker returns a PDF path.</summary>
    public void SetResumeFile(string path)
    {
        _newResumeSourcePath = path;
        EditResumePath = $"{Path.GetFileName(path)}  (new file)";
        FormMessage = "";
    }

    private void Save()
    {
        try
        {
            var draft = new RoleDraft
            {
                Title = EditTitle,
                Subject = EditSubject,
                Letter = EditLetter,
                RecipientsText = EditRecipientsText,
                NewResumeSourcePath = _newResumeSourcePath,
                // Only an existing role may keep its current CV; a new role must pick one explicitly.
                ExistingResumePath = _editingFolder != null ? SelectedRole?.Role.ResumePath : null,
                RolesFolder = _services.RolesFolder
            };
            var saved = _services.Roles.Save(draft, _editingFolder, _services.Settings.FullName);
            IsEditing = false;
            _editingFolder = null;
            _newResumeSourcePath = null;
            FormMessage = "";
            ReloadRoles(saved.FolderPath);
            SetStatus($"Role saved: {saved.Title}");
            _services.Notify("Role saved", $"{saved.Title} is ready with {saved.Recipients.Count} recipient(s).");
        }
        catch (Exception ex)
        {
            FormIsError = true;
            FormMessage = ex.Message;
        }
    }

    // ---------------- Actions ----------------

    private void ConfirmDelete()
    {
        if (PendingDelete is not { } item) return;
        PendingDelete = null;
        DeleteRole(item);
    }

    /// <summary>Deletes a role and removes just that row from the list (no full reload / re-filter).</summary>
    private void DeleteRole(RoleItemViewModel item)
    {
        if (!Roles.Contains(item)) return;
        try
        {
            _services.Roles.Delete(item.Role, _services.RolesFolder);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
            return;
        }

        bool wasSelected = ReferenceEquals(SelectedRole, item);
        int index = Roles.IndexOf(item);
        if (wasSelected)
        {
            if (IsEditing && string.Equals(_editingFolder, item.FolderPath, StringComparison.OrdinalIgnoreCase))
                CancelEdit();
            PendingDelete = null;
        }

        _allRoles.Remove(item);
        Roles.Remove(item);
        OnPropertyChanged(nameof(HasNoRoles));

        if (wasSelected)
        {
            // Pick the row that took its place (or the one above it) without rebuilding the list.
            SelectedRole = Roles.Count == 0 ? null : Roles[Math.Min(index, Roles.Count - 1)];
        }
        SetStatus($"Role deleted: {item.Title}");
        _services.Notify("Role deleted", $"{item.Title} was removed from your roles.");
    }

    private void Preview()
    {
        if (SelectedRole == null) return;
        try
        {
            var settings = _services.Settings;
            if (string.IsNullOrWhiteSpace(settings.Email))
                throw new InvalidOperationException("Set your sender email in Settings first.");
            string folder = Path.Combine(AppPaths.PreviewsFolder, RoleRepository.Slugify(SelectedRole.Title));
            string file = SmtpMailSender.Preview(SelectedRole.Role, settings, folder);
            SetStatus($"Preview saved: {file}");
            OpenFolder(folder);
        }
        catch (Exception ex)
        {
            SetStatus("Preview failed: " + ex.Message, isError: true);
        }
    }

    private void OpenPreviews()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.PreviewsFolder);
            OpenFolder(AppPaths.PreviewsFolder);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    /// <summary>Opens the CV attached to the selected role with the system PDF viewer.</summary>
    private void ViewResume()
    {
        if (SelectedRole == null) return;
        string path = SelectedRole.Role.ResumePath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            SetStatus("CV file was not found: " + path, isError: true);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus("Could not open CV: " + ex.Message, isError: true);
        }
    }

    /// <summary>Opens the role's folder with the attached CV selected.</summary>
    private void ShowResumeInFolder()
    {
        if (SelectedRole == null) return;
        string path = SelectedRole.Role.ResumePath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            SetStatus("CV file was not found: " + path, isError: true);
            return;
        }
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else
                OpenFolder(Path.GetDirectoryName(path)!);
        }
        catch (Exception ex)
        {
            SetStatus("Could not open the CV folder: " + ex.Message, isError: true);
        }
    }

    private async Task TestSendAsync()
    {
        if (SelectedRole == null) return;
        try
        {
            var settings = _services.Settings;
            if (string.IsNullOrWhiteSpace(settings.TestEmail))
                throw new InvalidOperationException("Set a test email address in Settings first.");
            string? password = _services.GetPassword();
            if (string.IsNullOrEmpty(password))
                throw new InvalidOperationException("Save your SMTP app password in Settings first.");
            SetStatus($"Sending test email to {settings.TestEmail}…");
            await SmtpMailSender.SendTestAsync(SelectedRole.Role, settings, password);
            SetStatus($"Test email accepted for {settings.TestEmail}");
        }
        catch (Exception ex)
        {
            SetStatus("Test failed: " + SmtpMailSender.DescribeError(ex), isError: true);
        }
    }

    private static void OpenFolder(string folder)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
        catch
        {
            // Opening the folder is a convenience; ignore shell errors.
        }
    }
}
