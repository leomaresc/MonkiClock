using Microsoft.Win32;

namespace MonkiClock.Core;

/// <summary>
/// "Start with Windows" via the per-user Run key. No admin rights, no Task Scheduler, no service.
/// </summary>
public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "MonkiClock";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
            return key?.GetValue(ValueName) is string s && s.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
            {
                // Portable by design: the app registers wherever the folder happens to sit. Moving
                // the folder invalidates this path, so the installer warns the user about it.
                var exe = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exe)) return false;

                key.SetValue(ValueName, $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch
        {
            // Never crash the app over a registry write.
            return false;
        }
    }

    /// <summary>
    /// The one place that changes the preference: keeps the registry, the in-memory setting and
    /// settings.json in step. The tray menu and the panel's footer both go through here.
    /// </summary>
    public static bool SetEnabled(AppSettings settings, bool enabled)
    {
        settings.StartWithWindows = enabled;
        var ok = Apply(enabled);
        SettingsStore.Save(settings);
        return ok;
    }
}
