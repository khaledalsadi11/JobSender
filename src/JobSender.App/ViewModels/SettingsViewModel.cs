using System.Net.Mail;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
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

    // Profile photo
    private Bitmap? _avatarImage;

    // Email verification
    private string _verifiedEmail = "";
    private string? _verificationCode;
    private string? _verificationEmail;
    private DateTime _verificationExpiresUtc;
    private bool _hasPendingVerification;
    private bool _isSendingVerification;
    private string _verificationCodeInput = "";
    private string _verifyMessage = "";
    private bool _verifyMessageIsError;

    public string FullName
    {
        get => _fullName;
        set { if (SetProperty(ref _fullName, value)) OnPropertyChanged(nameof(Initials)); }
    }

    public string Email
    {
        get => _email;
        set { if (SetProperty(ref _email, value)) { RaiseVerificationState(); OnPropertyChanged(nameof(CanCustomizeSmtp)); } }
    }

    public bool CanCustomizeSmtp => !SettingsStore.IsGmail(Email);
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

    // ---------- Profile photo ----------
    public Bitmap? AvatarImage { get => _avatarImage; private set { if (SetProperty(ref _avatarImage, value)) { OnPropertyChanged(nameof(HasAvatar)); OnPropertyChanged(nameof(HasNoAvatar)); } } }
    public bool HasAvatar => AvatarImage != null;
    public bool HasNoAvatar => AvatarImage == null;
    public string Initials => MakeInitials(FullName);

    // ---------- Email verification ----------
    public bool IsEmailVerified =>
        !string.IsNullOrWhiteSpace(Email) &&
        !string.IsNullOrWhiteSpace(_verifiedEmail) &&
        string.Equals(Email.Trim(), _verifiedEmail.Trim(), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Email.Trim(), _services.Settings.Email.Trim(), StringComparison.OrdinalIgnoreCase);
    public bool HasVerifiedEmail => IsEmailVerified;
    public bool HasUnverifiedEmail => !IsEmailVerified;
    public string VerificationHint => IsEmailVerified
        ? $"{_services.Settings.Email} is verified — this inbox belongs to you and sending is unlocked."
        : "We send a 6-digit code to your sender email to confirm it is yours. Save settings first, then send the code and enter it below to unlock sending.";
    public bool HasPendingVerification
    {
        get => _hasPendingVerification;
        private set
        {
            if (!SetProperty(ref _hasPendingVerification, value)) return;
            OnPropertyChanged(nameof(VerificationButtonText));
        }
    }
    public bool IsSendingVerification
    {
        get => _isSendingVerification;
        private set
        {
            if (!SetProperty(ref _isSendingVerification, value)) return;
            OnPropertyChanged(nameof(VerificationButtonText));
            OnPropertyChanged(nameof(SendVerificationCommandText));
        }
    }
    public string VerificationButtonText => IsSendingVerification
        ? "Sending…"
        : HasPendingVerification ? "Resend code" : "Send verification code";
    public string SendVerificationCommandText => VerificationButtonText;
    public string VerificationCodeInput { get => _verificationCodeInput; set => SetProperty(ref _verificationCodeInput, value); }
    public string VerifyMessage
    {
        get => _verifyMessage;
        private set
        {
            if (!SetProperty(ref _verifyMessage, value)) return;
            OnPropertyChanged(nameof(HasVerifyMessage));
            OnPropertyChanged(nameof(VerifyMessageBrush));
        }
    }
    public bool HasVerifyMessage => VerifyMessage.Length > 0;
    public bool VerifyMessageIsError { get => _verifyMessageIsError; private set { if (SetProperty(ref _verifyMessageIsError, value)) OnPropertyChanged(nameof(VerifyMessageBrush)); } }
    public IBrush VerifyMessageBrush => VerifyMessageIsError ? Palette.Danger : Palette.Success;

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
    public ICommand RemoveAvatarCommand { get; }
    public ICommand SendVerificationCommand { get; }
    public ICommand ConfirmVerificationCommand { get; }

    public SettingsViewModel(MainWindowViewModel shell, AppServices services)
    {
        _shell = shell;
        _services = services;
        SaveCommand = new RelayCommand(Save);
        RemovePasswordCommand = new RelayCommand(RemovePassword);
        RemoveAvatarCommand = new RelayCommand(RemoveAvatar);
        SendVerificationCommand = new AsyncRelayCommand(SendVerificationAsync);
        ConfirmVerificationCommand = new RelayCommand(ConfirmVerification);
    }

    public void Refresh()
    {
        LoadFromSettings();
        Message = "";
        VerifyMessage = "";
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
        _verifiedEmail = s.VerifiedEmail ?? "";
        _verificationCode = null;
        _verificationEmail = null;
        HasPendingVerification = false;
        VerificationCodeInput = "";
        VerifyMessage = "";
        AvatarImage = LoadBitmap(AppPaths.AvatarFile);
        OnPropertyChanged(nameof(PasswordHint));
        RaiseVerificationState();
    }

    /// <summary>Called by the view after the folder picker returns a path.</summary>
    public void SetRolesFolder(string path)
    {
        RolesFolder = path;
    }

    /// <summary>Called by the view after the image picker returns a profile photo path.</summary>
    public void SetAvatarFile(string path)
    {
        try
        {
            if (!File.Exists(path)) throw new InvalidDataException("The selected photo was not found.");
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp"))
                throw new InvalidDataException("Choose an image file (PNG, JPG, BMP or WebP).");
            Directory.CreateDirectory(AppPaths.Root);
            string temp = AppPaths.AvatarFile + ".tmp";
            File.Copy(path, temp, overwrite: true);
            var bitmap = LoadBitmap(temp);
            if (bitmap == null) throw new InvalidDataException("That file could not be read as an image.");
            File.Move(temp, AppPaths.AvatarFile, overwrite: true);
            AvatarImage = bitmap;
            _services.NotifyProfileChanged();
            SetMessage("Profile photo updated.", false);
        }
        catch (Exception ex)
        {
            SetMessage(ex.Message, true);
        }
    }

    private void RemoveAvatar()
    {
        try
        {
            AvatarImage = null;
            if (File.Exists(AppPaths.AvatarFile)) File.Delete(AppPaths.AvatarFile);
            _services.NotifyProfileChanged();
            SetMessage("Profile photo removed.", false);
        }
        catch (Exception ex)
        {
            SetMessage("Could not remove the photo: " + ex.Message, true);
        }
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
            if (SettingsStore.IsGmail(email))
            {
                SmtpHost = "smtp.gmail.com";
                SmtpPort = "587";
            }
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

            // Verification is tied to the exact email address that was confirmed.
            string verified = string.Equals(email, _verifiedEmail, StringComparison.OrdinalIgnoreCase) ? _verifiedEmail : "";
            var previousEmail = _services.Settings.Email;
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
                RolesFolder = RolesFolder.Trim(),
                VerifiedEmail = verified
            };
            _services.SaveSettings(settings);
            _verifiedEmail = verified;
            if (!string.Equals(previousEmail, email, StringComparison.OrdinalIgnoreCase))
            {
                _verificationCode = null;
                _verificationEmail = null;
                HasPendingVerification = false;
                VerificationCodeInput = "";
            }
            LoadFromSettings();
            SetMessage("Settings saved.", false);
            _services.Notify("Settings saved", "Your profile and sending preferences were updated.");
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
        _services.Notify("Password removed", "The saved SMTP password was removed from this device.");
    }

    // ---------------- Email verification ----------------

    private async Task SendVerificationAsync()
    {
        VerifyMessage = "";
        try
        {
            string email = Email.Trim();
            if (!MailAddress.TryCreate(email, out _)) throw new InvalidDataException("Enter a valid sender email address first.");
            var saved = _services.Settings;
            if (!string.Equals(email, saved.Email.Trim(), StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(SmtpHost.Trim(), saved.SmtpHost.Trim(), StringComparison.OrdinalIgnoreCase) ||
                SmtpPort.Trim() != saved.SmtpPort.ToString())
            {
                throw new InvalidOperationException("Save settings first, then send the verification code.");
            }
            string? password = _services.GetPassword();
            if (string.IsNullOrEmpty(password))
                throw new InvalidOperationException("Save your SMTP app password first, then send the verification code.");

            IsSendingVerification = true;
            SetVerifyMessage($"Sending a verification code to {email}…", false);
            string code = AppServices.GenerateVerificationCode();
            await SmtpMailSender.SendVerificationAsync(saved, password, code);
            _verificationCode = code;
            _verificationEmail = email;
            _verificationExpiresUtc = DateTime.UtcNow.AddMinutes(15);
            HasPendingVerification = true;
            VerificationCodeInput = "";
            SetVerifyMessage($"We sent a 6-digit code to {email}. Check your inbox (and spam), then enter it below.", false);
            _services.Notify("Verification code sent", $"We sent a 6-digit code to {email}. Enter it in Settings to verify your email.");
        }
        catch (Exception ex)
        {
            string message = ex is InvalidDataException or InvalidOperationException
                ? ex.Message
                : SmtpMailSender.DescribeError(ex);
            SetVerifyMessage(message, true);
        }
        finally
        {
            IsSendingVerification = false;
        }
    }

    private void ConfirmVerification()
    {
        VerifyMessage = "";
        try
        {
            if (string.IsNullOrEmpty(_verificationCode) || string.IsNullOrEmpty(_verificationEmail) || !HasPendingVerification)
                throw new InvalidOperationException("Send a verification code first.");
            string email = Email.Trim();
            if (!string.Equals(email, _verificationEmail, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(email, _services.Settings.Email.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("This code was sent to a different email address. Save your new email and send a new code.");
            if (DateTime.UtcNow > _verificationExpiresUtc)
                throw new InvalidOperationException("This code expired. Send a new verification code.");
            string entered = VerificationCodeInput.Trim();
            if (entered.Length == 0) throw new InvalidOperationException("Enter the 6-digit code from your inbox.");
            if (!string.Equals(entered, _verificationCode, StringComparison.Ordinal))
                throw new InvalidOperationException("Incorrect code. Check your inbox and try again.");

            var current = _services.Settings;
            var updated = new AppSettings
            {
                FullName = current.FullName,
                Email = current.Email,
                TestEmail = current.TestEmail,
                SmtpHost = current.SmtpHost,
                SmtpPort = current.SmtpPort,
                SmtpUseSsl = current.SmtpUseSsl,
                DelaySeconds = current.DelaySeconds,
                DailyLimit = current.DailyLimit,
                RolesFolder = current.RolesFolder,
                VerifiedEmail = current.Email.Trim()
            };
            _services.SaveSettings(updated);
            _verifiedEmail = updated.VerifiedEmail;
            _verificationCode = null;
            _verificationEmail = null;
            HasPendingVerification = false;
            VerificationCodeInput = "";
            RaiseVerificationState();
            SetVerifyMessage("Email verified! This inbox belongs to you and sending is unlocked.", false);
            _services.Notify("Email verified", $"{updated.Email} is verified — your sender address is ready to use.");
        }
        catch (Exception ex)
        {
            SetVerifyMessage(ex.Message, true);
        }
    }

    private void RaiseVerificationState()
    {
        OnPropertyChanged(nameof(IsEmailVerified));
        OnPropertyChanged(nameof(HasVerifiedEmail));
        OnPropertyChanged(nameof(HasUnverifiedEmail));
        OnPropertyChanged(nameof(VerificationHint));
    }

    private void SetVerifyMessage(string text, bool isError)
    {
        VerifyMessageIsError = isError;
        VerifyMessage = text;
    }

    private void SetMessage(string text, bool isError)
    {
        MessageIsError = isError;
        Message = text;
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
