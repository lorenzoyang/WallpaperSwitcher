using System.Reflection;
using Microsoft.Win32;

namespace WallpaperSwitcher.Core;

/// <summary>
/// Manages the current user's Windows startup registration for Wallpaper Switcher.
/// </summary>
/// <remarks>
/// Startup state is stored under the per-user <c>Run</c> registry key, so enabling startup does
/// not require administrator privileges in normal Windows configurations.
/// </remarks>
public static class StartupManager
{
    /// <summary>
    /// The per-user registry key where Windows reads startup commands.
    /// </summary>
    private const string RegistryKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>
    /// Gets the registry value name used for this application.
    /// </summary>
    private static string ApplicationName => Assembly.GetEntryAssembly()?.GetName().Name ?? "WallpaperSwitcher";

    /// <summary>
    /// Gets the executable path that should be launched by Windows at sign-in.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current process path cannot be resolved to an executable file.
    /// </exception>
    private static string ExecutablePath
    {
        get
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !exePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Failed to determine the correct executable path.");
            }

            return exePath;
        }
    }

    /// <summary>
    /// Enables or disables launch at Windows startup for the current user.
    /// </summary>
    /// <remarks>
    /// The registry is written only when the stored entry differs from the requested state, so this
    /// can run at every launch to point an enabled entry at the running executable after the
    /// portable app was moved or updated.
    /// </remarks>
    /// <param name="enable">
    /// <see langword="true"/> to register the app for startup; <see langword="false"/> to remove it.
    /// </param>
    /// <param name="startMinimized">
    /// <see langword="true"/> to add the <c>--minimized</c> startup argument.
    /// </param>
    /// <returns><see langword="true"/> when the requested registry update completes.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when enabling and the startup registry key or executable path cannot be resolved.
    /// </exception>
    public static bool SetStartupEnabled(bool enable, bool startMinimized = true)
    {
        if (enable)
        {
            WriteRunValueIfChanged(RegistryKeyPath, ApplicationName,
                BuildStartupCommand(ExecutablePath, startMinimized));
        }
        else
        {
            DeleteRunValueIfPresent(RegistryKeyPath, ApplicationName);
        }

        return true;
    }

    /// <summary>
    /// Writes a startup command unless the current user's registry key already stores it.
    /// </summary>
    /// <param name="registryKeyPath">The key path under <c>HKEY_CURRENT_USER</c>.</param>
    /// <param name="valueName">The registry value name to write.</param>
    /// <param name="command">The command line Windows should run at sign-in.</param>
    /// <returns><see langword="true"/> when the registry value was written.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the registry key does not exist.</exception>
    internal static bool WriteRunValueIfChanged(string registryKeyPath, string valueName, string command)
    {
        // Compare through a read-only handle so an unchanged entry never needs write access.
        using (var readKey = OpenExistingKey(registryKeyPath, writable: false))
        {
            if (readKey.GetValue(valueName) is string current &&
                string.Equals(current, command, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        using var key = OpenExistingKey(registryKeyPath, writable: true);
        key.SetValue(valueName, command);
        return true;
    }

    /// <summary>
    /// Removes a startup command when the current user's registry key stores one.
    /// </summary>
    /// <param name="registryKeyPath">The key path under <c>HKEY_CURRENT_USER</c>.</param>
    /// <param name="valueName">The registry value name to remove.</param>
    /// <returns><see langword="true"/> when the registry value was removed.</returns>
    internal static bool DeleteRunValueIfPresent(string registryKeyPath, string valueName)
    {
        using (var readKey = Registry.CurrentUser.OpenSubKey(registryKeyPath))
        {
            if (readKey?.GetValue(valueName) is null)
            {
                return false;
            }
        }

        using var key = OpenExistingKey(registryKeyPath, writable: true);
        key.DeleteValue(valueName, throwOnMissingValue: false);
        return true;
    }

    private static RegistryKey OpenExistingKey(string registryKeyPath, bool writable)
    {
        return Registry.CurrentUser.OpenSubKey(registryKeyPath, writable)
               ?? throw new InvalidOperationException("Unable to access Windows startup registry key");
    }

    /// <summary>
    /// Builds the quoted command line stored in the Windows startup registry value.
    /// </summary>
    /// <param name="executablePath">The executable path to launch.</param>
    /// <param name="startMinimized">Whether to append the <c>--minimized</c> startup argument.</param>
    /// <returns>The complete command line to write to the Run registry key.</returns>
    internal static string BuildStartupCommand(string executablePath, bool startMinimized)
    {
        var command = $"\"{executablePath}\"";
        return startMinimized ? $"{command} --minimized" : command;
    }
}
