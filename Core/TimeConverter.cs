using System.Globalization;

namespace MonkiClock.Core;

/// <summary>
/// The whole "engine": instant + zone -> localized wall clock. Pure BCL, no state, allocation-light.
/// </summary>
public static class TimeConverter
{
    private static readonly Dictionary<string, TimeZoneInfo> Cache = new();

    public static TimeZoneInfo Zone(string tzId)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(tzId, out var tz)) return tz;
            tz = TimeZoneInfo.FindSystemTimeZoneById(tzId);
            Cache[tzId] = tz;
            return tz;
        }
    }

    public static DateTimeOffset InZone(DateTimeOffset instant, string tzId)
        => TimeZoneInfo.ConvertTime(instant, Zone(tzId));

    /// <summary>"UTC-3" / "UTC+5:30" — Windows does not expose zone abbreviations.</summary>
    public static string OffsetLabel(DateTimeOffset local)
    {
        var off = local.Offset;
        string sign = off < TimeSpan.Zero ? "\u2212" : "+";
        var abs = off.Duration();
        return abs.Minutes == 0
            ? string.Create(CultureInfo.InvariantCulture, $"UTC{sign}{abs.Hours}")
            : string.Create(CultureInfo.InvariantCulture, $"UTC{sign}{abs.Hours}:{abs.Minutes:00}");
    }

    /// <summary>Short tz name from the OS, e.g. "Chile Standard Time"; used as a tooltip fallback.</summary>
    public static string ZoneDisplayName(string tzId) => Zone(tzId).DisplayName;

    public static string FormatTime(DateTimeOffset local) => local.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string FormatDate(DateTimeOffset local)
    {
        var now = DateTimeOffset.Now;
        if (local.Date == now.Date) return "hoy";
        if (local.Date == now.Date.AddDays(1)) return "mañana";
        if (local.Date == now.Date.AddDays(-1)) return "ayer";
        return local.ToString("d MMM", CultureInfo.CurrentCulture);
    }

    /// <summary>Try to parse a user-typed "HH:mm" / "H:mm" / "Hmm" / "H.mm".</summary>
    public static bool TryParseTime(string? text, out TimeSpan time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var s = text.Trim().Replace('.', ':');
        if (s.Contains(':'))
        {
            var parts = s.Split(':');
            if (parts.Length != 2) return false;
            if (!int.TryParse(parts[0], out int h) || !int.TryParse(parts[1], out int m)) return false;
            if (h is < 0 or > 23 || m is < 0 or > 59) return false;
            time = new TimeSpan(h, m, 0);
            return true;
        }

        if (!int.TryParse(s, out int raw)) return false;
        int hh = raw / 100, mm = raw % 100;
        if (hh is < 0 or > 23 || raw % 100 > 59) return false;
        time = new TimeSpan(hh, mm, 0);
        return true;
    }

    /// <summary>Build an instant for a wall-clock time in a given zone (DST-aware, no ambiguity guessing beyond the OS rules).</summary>
    public static DateTimeOffset WallClockInZone(DateTimeOffset reference, string tzId, TimeSpan timeOfDay)
    {
        var localRef = InZone(reference, tzId);
        var naive = new DateTime(localRef.Year, localRef.Month, localRef.Day, 0, 0, 0, DateTimeKind.Unspecified).Add(timeOfDay);
        var offset = Zone(tzId).GetUtcOffset(naive);
        return new DateTimeOffset(naive, offset);
    }
}
