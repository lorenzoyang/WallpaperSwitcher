using WallpaperSwitcher.Core.GlobalHotkey;
using WallpaperSwitcher.Core.Wallpaper;

namespace WallpaperSwitcher.Desktop;

public partial class MainForm
{
    private bool _isSettingsDialogOpen;

    private async Task LoadInitialSettingsAsync()
    {
        if (!TryBeginInitialSettingsLoad())
        {
            return;
        }

        ReconcileStartupRegistration();
        PopulateComponentsFromInitialSettings();
        ShowHotkeyLoadWarning(await _hotkeyService.LoadHotkeysAsync());
    }

    private void LoadInitialSettings()
    {
        if (!TryBeginInitialSettingsLoad())
        {
            return;
        }

        ReconcileStartupRegistration();
        PopulateComponentsFromInitialSettings();
        ShowHotkeyLoadWarning(_hotkeyService.LoadHotkeys());
    }

    private static Action<bool>? CreateStartupRegistrationSync()
    {
#if DEBUG
        // Debug builds share settings.json with the installed release, so they must not move its
        // startup entry to the build output folder.
        return null;
#else
        return enabled => Core.StartupManager.SetStartupEnabled(enabled);
#endif
    }

    /// <summary>
    /// Points the Windows startup entry at the running executable, or removes it, to match the
    /// saved preference.
    /// </summary>
    /// <remarks>
    /// Each portable release is extracted to a new folder, so an entry written by an older version
    /// can point to an executable that no longer exists.
    /// </remarks>
    private void ReconcileStartupRegistration()
    {
        if (_syncStartupRegistration is null)
        {
            return;
        }

        try
        {
            _syncStartupRegistration(_appSettings.LaunchAtStartup);
        }
        catch (Exception)
        {
            // Background maintenance must not block startup; the previous entry stays in place, and
            // toggling the option in Settings still reports registration errors.
        }
    }

    private static void ShowHotkeyLoadWarning(HotkeyLoadResult result)
    {
        if (!result.HasFailures)
        {
            return;
        }

        var failedHotkeys = string.Join(
            Environment.NewLine,
            result.Failures.Select(failure =>
                $"- {failure.HotkeyInfo.Name}: {failure.HotkeyInfo.Hotkey}")
        );

        FormHelper.ShowWarningMessage(
            "Some saved hotkeys could not be registered and have been disabled:\n\n" +
            $"{failedHotkeys}\n\n" +
            "They may already be used by Windows or another app. Open Settings to bind new hotkeys.",
            "Hotkeys Disabled"
        );
    }

    private bool TryBeginInitialSettingsLoad()
    {
        if (HasLoadedInitialSettings)
        {
            return false;
        }

        HasLoadedInitialSettings = true;
        return true;
    }

    /// <summary>
    /// Creates the wallpaper manager implementation for the persisted mode index.
    /// </summary>
    /// <remarks>
    /// Invalid persisted values fall back to native Windows slideshow mode.
    /// </remarks>
    private static WallpaperManager CreateWallpaperManager(int selectedModeIndex)
    {
        return NormalizeModeIndex(selectedModeIndex) switch
        {
            NativeModeIndex => new NativeWallpaperManager(),
            CustomModeIndex => new CustomWallpaperManager(),
            _ => new NativeWallpaperManager()
        };
    }

    private static int NormalizeModeIndex(int selectedModeIndex)
    {
        return selectedModeIndex is NativeModeIndex or CustomModeIndex
            ? selectedModeIndex
            : NativeModeIndex;
    }

    private void PopulateComponentsFromInitialSettings()
    {
        ResetFolderComboBoxes();
        foreach (var folderPath in _appSettings.WallpaperFolders)
        {
            AddFolderToComboBoxes(folderPath);
        }

        modeComboBox.SelectedIndexChanged -= modeComboBox_SelectedIndexChanged;
        modeComboBox.SelectedIndex = NormalizeModeIndex(_appSettings.SelectedModeIndex);
        modeComboBox.SelectedIndexChanged += modeComboBox_SelectedIndexChanged;

        SelectFolderIfConfigured(_appSettings.LastSelectedFolder);
    }

    private void SaveSettings()
    {
        _appSettings.SelectedModeIndex = NormalizeModeIndex(modeComboBox.SelectedIndex);

        _appSettingsStorage.Save(_appSettings);
    }

    private IEnumerable<string> GetConfiguredFolders()
    {
        return _appSettings.WallpaperFolders;
    }

    private void ResetFolderComboBoxes()
    {
        currentFolderComboBox.Items.Clear();
        removeFolderComboBox.Items.Clear();
    }

    private void AddFolderToComboBoxes(string folderPath)
    {
        currentFolderComboBox.Items.Add(folderPath);
        removeFolderComboBox.Items.Add(folderPath);
    }

    private void RemoveFolderFromComboBoxes(string folderPath)
    {
        currentFolderComboBox.Items.Remove(folderPath);
        removeFolderComboBox.Items.Remove(folderPath);
    }

    private void SelectFolderIfConfigured(string folderPath)
    {
        if (!string.IsNullOrEmpty(folderPath) && currentFolderComboBox.Items.Contains(folderPath))
        {
            currentFolderComboBox.SelectedItem = folderPath;
        }
    }

    private async void MainForm_Load(object sender, EventArgs e)
    {
        try
        {
            await LoadInitialSettingsAsync();
        }
        catch (Exception exception)
        {
            FormHelper.ShowErrorMessageWithLink(
                $"An error occurred while loading settings: {exception.Message}\n\n" +
                "The application will now exit.");
            IsExiting = true;
            _trayIcon.Visible = false;
            Application.Exit();
        }
    }

    private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && !IsExiting)
        {
            e.Cancel = true;
            MinimizeToTray();
            return;
        }

        SaveSettings();
    }

    private void modeComboBox_SelectedIndexChanged(object? sender, EventArgs e)
    {
        FormHelper.ShowSuccessMessage(
            "You have changed the wallpaper mode.\n\n" +
            "The change will take effect after restarting the application.",
            "Restart Required"
        );
        SaveSettings();
    }

    private void settingsButton_Click(object? sender, EventArgs e)
    {
        // The tray menu can invoke this handler while the owner window is disabled by ShowDialog.
        if (_isSettingsDialogOpen)
        {
            return;
        }

        _isSettingsDialogOpen = true;
        try
        {
            using var settingsForm = new SettingsForm(
                _hotkeyService,
                GetConfiguredFolders().ToList(),
                _appSettingsStorage,
                _appSettings
            );

            DialogResult result;
            // Let the settings dialog record registered shortcuts without executing their actions.
            _hotkeyService.HotkeyPressed -= HandleHotkeyPressed;
            try
            {
                result = settingsForm.ShowDialog(this);
            }
            finally
            {
                _hotkeyService.HotkeyPressed += HandleHotkeyPressed;
            }

            if (result == DialogResult.OK && settingsForm.HasSavedChanges)
            {
                FormHelper.ShowSuccessMessage("Settings saved successfully.");
            }
        }
        finally
        {
            _isSettingsDialogOpen = false;
        }
    }
}
