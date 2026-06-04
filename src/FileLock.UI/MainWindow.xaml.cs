using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Windows.Security.Credentials.UI;
using FileLock.Core;

namespace FileLock.UI;

public partial class MainWindow : Window
{
    private static readonly Brush IdleBorder = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));
    private static readonly Brush ActiveBorder = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));
    private static readonly Brush ActiveFill = new SolidColorBrush(Color.FromRgb(0xEF, 0xF6, 0xFF));
    private static readonly Brush IdleFill = new SolidColorBrush(Colors.White);
    private static readonly Brush ErrorText = new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C));
    private static readonly Brush OkText = new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D));
    private static readonly Brush NormalText = new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51));

    private readonly SettingsStore _settings = new(App.BaseDir);
    private readonly LockToggleService _service = new(App.BaseDir);
    private bool _busy;

    public MainWindow(string? notice = null)
    {
        InitializeComponent();
        StorageHint.Text = _service.Backups.BackupDirectory;
        StorageHint.ToolTip = _service.Backups.BackupDirectory;

        if (_settings.HasPassword)
            ShowMainView();
        else
            ShowPasswordView(isChange: false);

        // An optional heads-up from the launcher (e.g. a --password passed with no files),
        // shown in whichever view is currently up.
        if (!string.IsNullOrEmpty(notice))
        {
            if (_settings.HasPassword)
                SetStatus(notice, NormalText);
            else
                SetSetupStatus(notice, NormalText);
        }
    }

    // ── View switching ───────────────────────────────────────────────────────────

    private void ShowPasswordView(bool isChange)
    {
        PasswordInput.Clear();
        ConfirmInput.Clear();
        SetSetupStatus(string.Empty, NormalText);

        if (isChange)
        {
            PasswordHeading.Text = "Change your password";
            PasswordSubtext.Text = "Enter a new password below. It's stored encrypted in this app's folder.";
            SaveButton.Content = "Save password";
            CancelButton.Visibility = Visibility.Visible;
            ChangeNote.Visibility = Visibility.Visible;
        }
        else
        {
            PasswordHeading.Text = "Set your password";
            PasswordSubtext.Text = "You'll use this every time you lock or unlock a file. It's stored encrypted in this app's folder.";
            SaveButton.Content = "Set password";
            CancelButton.Visibility = Visibility.Collapsed;
            ChangeNote.Visibility = Visibility.Collapsed;
        }

        MainView.Visibility = Visibility.Collapsed;
        PasswordView.Visibility = Visibility.Visible;
        PasswordInput.Focus();
    }

    private void ShowMainView()
    {
        PasswordView.Visibility = Visibility.Collapsed;
        MainView.Visibility = Visibility.Visible;
        SetStatus("A password is set. Drop a file to lock or unlock it.", NormalText);
    }

    // ── Password setup ───────────────────────────────────────────────────────────

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        string pw = PasswordInput.Password;
        string confirm = ConfirmInput.Password;

        if (string.IsNullOrEmpty(pw))
        {
            SetSetupStatus("Enter a password.", ErrorText);
            PasswordInput.Focus();
            return;
        }
        if (PasswordPolicy.Validate(pw) is string policyError)
        {
            SetSetupStatus(policyError, ErrorText);
            PasswordInput.Focus();
            return;
        }
        if (pw != confirm)
        {
            SetSetupStatus("The two passwords don't match.", ErrorText);
            ConfirmInput.Focus();
            return;
        }

        try
        {
            _settings.SetPassword(pw);
            PasswordInput.Clear();
            ConfirmInput.Clear();
            ShowMainView();
        }
        catch (Exception ex)
        {
            SetSetupStatus("Couldn't save the password: " + ex.Message, ErrorText);
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        // Cancel is only reachable while changing an existing password.
        ShowMainView();
    }

    private async void ChangePasswordButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
            return;

        // Step-up auth: re-verify it's really the signed-in user before letting them
        // change the master password. If Windows Hello isn't set up, we trust the
        // account (our standing philosophy) and let the change proceed.
        ChangePasswordButton.IsEnabled = false;
        try
        {
            if (!await VerifyUserAsync())
            {
                SetStatus("Password change canceled.", NormalText);
                return;
            }
        }
        finally
        {
            ChangePasswordButton.IsEnabled = true;
        }

        ShowPasswordView(isChange: true);
    }

    /// <summary>
    /// Asks Windows Hello (PIN / fingerprint / face) to confirm the current user.
    /// Returns true if verified — or if Hello isn't available, in which case we fall
    /// back to trusting the signed-in account rather than blocking the change.
    /// </summary>
    private static async Task<bool> VerifyUserAsync()
    {
        try
        {
            UserConsentVerifierAvailability availability =
                await UserConsentVerifier.CheckAvailabilityAsync();
            if (availability != UserConsentVerifierAvailability.Available)
                return true;

            UserConsentVerificationResult result =
                await UserConsentVerifier.RequestVerificationAsync(
                    "Verify it's you to change the FileLock password.");
            return result == UserConsentVerificationResult.Verified;
        }
        catch
        {
            // If the Hello prompt can't be shown for any reason, don't lock the user
            // out of their own setting — fall back to the trusted-account assumption.
            return true;
        }
    }

    // ── Drag visuals ───────────────────────────────────────────────────────────

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        bool canDrop = !_busy && _settings.HasPassword
            && MainView.Visibility == Visibility.Visible
            && e.Data.GetDataPresent(DataFormats.FileDrop);

        e.Effects = canDrop ? DragDropEffects.Copy : DragDropEffects.None;
        if (canDrop)
        {
            DropZone.BorderBrush = ActiveBorder;
            DropZone.Background = ActiveFill;
        }
        e.Handled = true;
    }

    private void Window_DragLeave(object sender, DragEventArgs e)
    {
        ResetDropZoneVisual();
        e.Handled = true;
    }

    private void ResetDropZoneVisual()
    {
        DropZone.BorderBrush = IdleBorder;
        DropZone.Background = IdleFill;
    }

    // ── Drop ────────────────────────────────────────────────────────────────────

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        ResetDropZoneVisual();

        if (_busy || !e.Data.GetDataPresent(DataFormats.FileDrop))
            return;

        if (!_settings.HasPassword)
        {
            ShowPasswordView(isChange: false);
            SetSetupStatus("Set a password first, then drop the file again.", ErrorText);
            return;
        }

        var paths = (string[])e.Data.GetData(DataFormats.FileDrop)!;
        if (paths.Length == 0)
            return;

        string password = _settings.GetPassword();
        await RunToggleAsync(paths, password);
    }

    private async Task RunToggleAsync(string[] paths, string password)
    {
        SetBusy(true);
        SetStatus(paths.Length == 1 ? "Working…" : $"Working on {paths.Length} files…", NormalText);

        try
        {
            (int locked, int unlocked, List<string> failures, ToggleResult? last) = await Task.Run(() =>
            {
                int l = 0, u = 0;
                var fails = new List<string>();
                ToggleResult? lastResult = null;
                foreach (string path in paths)
                {
                    try
                    {
                        ToggleResult r = _service.Process(path, password);
                        if (r.Operation == LockOperation.Locked) l++; else u++;
                        lastResult = r;
                    }
                    catch (Exception ex)
                    {
                        fails.Add($"{Path.GetFileName(path)}: {Friendly(ex)}");
                    }
                }
                return (l, u, fails, lastResult);
            });

            if (paths.Length == 1 && failures.Count == 0 && last is not null)
            {
                string verb = last.Operation == LockOperation.Locked ? "Locked" : "Unlocked";
                SetStatus($"✅ {verb}: {last.OriginalName}", OkText);
                RevealInExplorer(last.Path);
            }
            else if (failures.Count == 0)
            {
                SetStatus($"✅ Done — locked {locked}, unlocked {unlocked}.", OkText);
            }
            else
            {
                string head = $"Locked {locked}, unlocked {unlocked}, {failures.Count} failed:";
                SetStatus(head + "\n" + string.Join("\n", failures), ErrorText);
            }
        }
        finally
        {
            SetBusy(false);
        }
    }

    // ── Storage ──────────────────────────────────────────────────────────────────

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string dir = _service.Backups.BackupDirectory;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus("Couldn't open the folder: " + ex.Message, ErrorText);
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────

    private static string Friendly(Exception ex) => ex switch
    {
        WrongPasswordException => "wrong password, or the file was changed",
        BadFormatException => "not a FileLock file",
        FileTooLargeException => ex.Message,
        FileNotFoundException => "file not found",
        UnauthorizedAccessException => "permission denied (is the app folder writable?)",
        _ => ex.Message,
    };

    private void SetBusy(bool busy)
    {
        _busy = busy;
        ChangePasswordButton.IsEnabled = !busy;
        Cursor = busy ? Cursors.Wait : Cursors.Arrow;
    }

    private void SetStatus(string message, Brush color)
    {
        StatusText.Text = message;
        StatusText.Foreground = color;
    }

    private void SetSetupStatus(string message, Brush color)
    {
        SetupStatus.Text = message;
        SetupStatus.Foreground = color;
    }

    private static void RevealInExplorer(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
            {
                UseShellExecute = true
            });
        }
        catch
        {
            // Revealing the file is a nicety; never fail the operation over it.
        }
    }
}
