using System.Text.Json;
using System.Text.Json.Serialization;

namespace MonkiClock.Core;

/// <summary>User preferences. Persisted as JSON under %APPDATA%\MonkiClock.</summary>
public sealed class AppSettings
{
        public List<string> Pinned { get; set; } = new()
    {
        ZoneCatalog.Santiago,
        "America/New_York",
        "America/Chicago",
        "America/Denver",
        "America/Phoenix",
        "America/Los_Angeles",
        "America/Anchorage",
        "America/Adak",
        "Pacific/Honolulu",
    };

    public string Origin { get; set; } = ZoneCatalog.Santiago;

    /// <summary>
    /// Off by default: autostart is opt-in, set by Instalar.cmd. Nobody should get a registry entry
    /// just from double-clicking the .exe.
    /// </summary>
    public bool StartWithWindows { get; set; } = false;

    /// <summary>When true the flyout opens showing the current time ("now" mode); typing switches to a fixed time.</summary>
    public bool LiveByDefault { get; set; } = true;

    /// <summary>Palette id from <c>Theme.Ids</c>: "auto" follows Windows, the rest are fixed.</summary>
    public string Theme { get; set; } = "auto";

    public int HotkeyModifiers { get; set; } = 0x0001 | 0x0004 | 0x4000; // ALT | SHIFT | NOREPEAT
    public int HotkeyKey { get; set; } = 0x54;                          // 'T'
    public bool HotkeyEnabled { get; set; } = true;
}

/// <summary>Source-generated JSON context — required under Native AOT (no reflection-based serialization).</summary>
[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(AppSettings))]
internal partial class SettingsJsonContext : JsonSerializerContext;

public static class SettingsStore
{
    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MonkiClock");

    private static readonly string File = Path.Combine(Dir, "settings.json");

    public static string FilePath => File;

    public static AppSettings Load()
    {
        if (!System.IO.File.Exists(File)) return new AppSettings();

        try
        {
            var json = System.IO.File.ReadAllText(File);
            var loaded = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings);
            if (loaded is not null && loaded.Pinned.Count > 0) return loaded;
        }
        catch (Exception ex)
        {
            Diag.Log("SettingsStore.Load", ex);
        }

        // A read we could not understand must not silently become "the user's cities are gone": the
        // app saves on exit, so returning defaults would overwrite the file with them. Park the
        // original bytes somewhere recoverable and start clean instead.
        try
        {
            var quarantine = Path.Combine(Dir, $"settings.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            System.IO.File.Move(File, quarantine, overwrite: true);
            Diag.Trace($"SettingsStore: unreadable settings moved to {quarantine}");
        }
        catch
        {
            // Quarantine is best effort; never block startup over it.
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var json = JsonSerializer.Serialize(settings, SettingsJsonContext.Default.AppSettings);
            System.IO.File.WriteAllText(File, json);
        }
        catch
        {
            // Best effort only.
        }
    }
}
