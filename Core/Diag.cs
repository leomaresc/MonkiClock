using System.Text;

namespace MonkiClock.Core;

/// <summary>
/// Last-resort diagnostics. A tray app has no console and no window, so an unhandled exception
/// would otherwise vanish (or pop WinForms' default dialog). We log to %APPDATA%\MonkiClock\error.log.
/// </summary>
public static class Diag
{
    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MonkiClock");

    public static string LogPath => Path.Combine(Dir, "error.log");

    public static void Log(string source, Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var sb = new StringBuilder();
            sb.AppendLine($"--- {DateTimeOffset.Now:O} | {source} ---");
            sb.AppendLine(ex?.ToString() ?? "(no exception object)");
            sb.AppendLine();
            File.AppendAllText(LogPath, sb.ToString());
        }
        catch
        {
            // Diagnostics must never throw.
        }
    }

    /// <summary>Execution trace, enabled with MONKICLOCK_TRACE=1. Used to verify tray/flyout lifecycle.</summary>
    public static void Trace(string message)
    {
        if (Environment.GetEnvironmentVariable("MONKICLOCK_TRACE") is not "1") return;

        try
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(
                Path.Combine(Dir, "trace.log"),
                $"{DateTimeOffset.Now:HH:mm:ss.fff} [{Environment.CurrentManagedThreadId}] {message}{Environment.NewLine}");
        }
        catch
        {
            // ignore
        }
    }
}
