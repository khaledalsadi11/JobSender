using System.Net.Mail;
using System.Windows.Input;
using Avalonia.Media;
using JobSender.App.Services;
using JobSender.Core.Models;
using JobSender.Core.Services;

namespace JobSender.App.ViewModels;

public sealed class SettingsViewModel : ViewModelBase, IRefreshable
{
    private readonly MainWindowViewModel _shell;
    private readonly AppServices _services;

    private string _fullName = "";
    private string _email = "";
    private string _testEmail = "";
    private string _smtpHost = "";
    private string _smtpPort = "";
    private string _delaySecondsText = "";
    private string _dailyLimitText = "";
    private string _rolesFolder = "";
    private string _password = "";
    private bool _hasSavedPassword;
    private string _effectiveRolesFolder = "";
    private string _message = "";
    private bool _messageIsError;

    public string FullName { get => _fullName; set => SetProperty(ref _fullName, value); }
    public string Email { get => _email; set => SetProperty(ref _email, value); }
    public string TestEmail { get => _testEmail; set => SetProperty(ref _testEmail, value); }
    public string SmtpHost { get => _smtpHost; set => SetProperty(ref _smtpHost, value); }
    public string SmtpPort { get => _smtpPort; set => SetProperty(ref _smtpPort, value); }
    public string DelaySecondsText { get => _delaySecondsText; set => SetProperty(ref _delaySecondsText, value); }
    public string DailyLimitText { get => _dailyLimitText; set => SetProperty(ref _dailyLimitText, value); }
    public string RolesFolder { get => _rolesFolder; set => SetProperty(ref _rolesFolder, value); }
    public string Password { get => _password; set => SetProperty(ref _password, value); }
    public bool HasSavedPassword { get => _hasSavedPassword; private set { if (SetProperty(ref _hasSavedPassword, value)) OnPropertyChanged(nameof(HasNoSavedPassword)); } }
    public bool HasNoSavedPassword => !HasSavedPassword;
    public string PasswordHint => HasSavedPassword
        ? "A password is saved securely on this device. Type a new one only if you want to replace it."
        : "No password saved yet. Paste your Gmail App Password (16 characters) or SMTP password.";
    public string EffectiveRolesFolder { get => _effectiveRolesFolder; private set => SetProperty(ref _effectiveRolesFolder, value); }

    public string Message
    {
        get => _message;
        private set
        {
            if (!SetProperty(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
            OnPropertyChanged(nameof(MessageBrush));
        }
    }
    public bool HasMessage => Message.Length > 0;
    public bool MessageIsError { get => _messageIsError; private set { if (SetProperty(ref _messageIsError, value)) OnPropertyChanged(nameof(MessageBrush)); } }
    public IBrush MessageBrush => MessageIsError ? Palette.Danger : Palette.Success;

    public ICommand SaveCommand { get; }
    public ICommand RemovePasswordCommand { get; }

    public SettingsViewModel(MainWindowViewModel shell, AppServices services)
    {
        _shell = shell;
        _services = services;
        SaveCommand = new RelayCommand(Save);
        RemovePasswordCommand = new RelayCommand(RemovePassword);
    }

    public void Refresh()
    {
        LoadFromSettings();
        Message = "";
    }

    private void LoadFromSettings()
    {
        var s = _services.Settings;
        FullName = s.FullName;
        Email = s.Email;
        TestEmail = s.TestEmail;
        SmtpHost = s.SmtpHost;
        SmtpPort = s.SmtpPort.ToString();
        DelaySecondsText = s.DelaySeconds.ToString();
        DailyLimitText = s.DailyLimit.ToString();
        RolesFolder = s.RolesFolder;
        Password = "";
        HasSavedPassword = SecretStore.HasSecret;
        EffectiveRolesFolder = _services.RolesFolder;
        OnPropertyChanged(nameof(PasswordHint));
    }

    /// <summary>Called by the view after the folder picker returns a path.</summary>
    public void SetRolesFolder(string path)
    {
        RolesFolder = path;
    }

    private void Save()
    {
        try
        {
            string fullName = FullName.Trim();
            if (fullName.Length == 0) throw new InvalidDataException("Full name is required.");
            string email = Email.Trim();
            if (!MailAddress.TryCreate(email, out _)) throw new InvalidDataException("Enter a valid sender email address.");
            string testEmail = TestEmail.Trim();
            if (testEmail.Length > 0 && !MailAddress.TryCreate(testEmail, out _))
                throw new InvalidDataException("The test email address is not valid.");
            if (!int.TryParse(SmtpPort.Trim(), out int port) || port < 1 || port > 65535)
                throw new InvalidDataException("SMTP port must be a number between 1 and 65535 (587 for Gmail).");
            if (!int.TryParse(DelaySecondsText.Trim(), out int delay) || delay < 0 || delay > 3600)
                throw new InvalidDataException("Delay must be between 0 and 3600 seconds.");
            if (!int.TryParse(DailyLimitText.Trim(), out int limit) || limit < 1 || limit > 500)
                throw new InvalidDataException("Daily limit must be between 1 and 500 (Gmail free accounts allow about 500 recipients per day).");
            string host = SmtpHost.Trim();
            if (host.Length == 0) throw new InvalidDataException("SMTP server is required.");

            string password = Password.Trim();
            if (password.Length > 0) SecretStore.Save(SmtpMailSender.NormalizePassword(password));

            var settings = new AppSettings
            {
                FullName = fullName,
                Email = email,
                TestEmail = testEmail,
                SmtpHost = host,
                SmtpPort = port,
                SmtpUseSsl = true,
                DelaySeconds = delay,
                DailyLimit = limit,
                RolesFolder = RolesFolder.Trim()
            };
            _services.SaveSettings(settings);
            LoadFromSettings();
            SetMessage("Settings saved.", false);
        }
        catch (Exception ex)
        {
            SetMessage(ex.Message, true);
        }
    }

    private void RemovePassword()
    {
        SecretStore.Clear();
        LoadFromSettings();
        SetMessage("Saved password removed.", false);
    }

    private void SetMessage(string text, bool isError)
    {
        MessageIsError = isError;
        Message = text;
    }
}
