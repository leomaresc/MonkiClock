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

    /// <summary>"UTC-3" / "UTC+5:30"; a zero offset is just "UTC".</summary>
    public static string OffsetLabel(DateTimeOffset local)
    {
        var off = local.Offset;
        if (off == TimeSpan.Zero) return "UTC";

        string sign = off < TimeSpan.Zero ? "\u2212" : "+";
        var abs = off.Duration();
        return abs.Minutes == 0
            ? string.Create(CultureInfo.InvariantCulture, $"UTC{sign}{abs.Hours}")
            : string.Create(CultureInfo.InvariantCulture, $"UTC{sign}{abs.Hours}:{abs.Minutes:00}");
    }

    /// <summary>"−3" / "+5:30" / "0" — compact left-column offset.</summary>
    public static string OffsetNumber(DateTimeOffset local)
    {
        var off = local.Offset;
        if (off == TimeSpan.Zero) return "0";

        string sign = off < TimeSpan.Zero ? "\u2212" : "+";
        var abs = off.Duration();
        return abs.Minutes == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{sign}{abs.Hours}")
            : string.Create(CultureInfo.InvariantCulture, $"{sign}{abs.Hours}:{abs.Minutes:00}");
    }

    /// <summary>
    /// English abbreviations (EST/EDT, CLT/CLST, ...). Windows does not expose them anywhere —
    /// TimeZoneInfo only has "Eastern Standard Time"-style names — so the zones we ship are listed
    /// here by hand. The daylight pick comes from the same TimeZoneInfo that produces the offset,
    /// so abbreviation and offset can never disagree. Unknown zones simply get no abbreviation.
    /// </summary>
    private static readonly Dictionary<string, (string Standard, string? Daylight)> Abbreviations =
        new(StringComparer.Ordinal)
        {
            // Chile
            ["America/Santiago"] = ("CLT", "CLST"),
            ["America/Punta_Arenas"] = ("CLT", null),   // Magallanes has no DST
            ["Pacific/Easter"] = ("EAST", "EASST"),

            // USA — the main use case
            ["America/New_York"] = ("EST", "EDT"),
            ["America/Chicago"] = ("CST", "CDT"),
            ["America/Denver"] = ("MST", "MDT"),
            ["America/Los_Angeles"] = ("PST", "PDT"),
            ["America/Anchorage"] = ("AKST", "AKDT"),
            ["Pacific/Honolulu"] = ("HST", null),
            ["America/Phoenix"] = ("MST", null),        // Arizona has no DST

            // LatAm
            ["America/Mexico_City"] = ("CST", null),    // no DST since 2022
            ["America/Bogota"] = ("COT", null),
            ["America/Lima"] = ("PET", null),
            ["America/Argentina/Buenos_Aires"] = ("ART", null),
            ["America/Sao_Paulo"] = ("BRT", null),      // no DST since 2019

            // Europa
            ["Europe/Madrid"] = ("CET", "CEST"),
            ["Europe/London"] = ("GMT", "BST"),
            ["Europe/Paris"] = ("CET", "CEST"),
            ["Europe/Berlin"] = ("CET", "CEST"),
            ["Europe/Amsterdam"] = ("CET", "CEST"),
            ["Europe/Lisbon"] = ("WET", "WEST"),
            ["Europe/Moscow"] = ("MSK", null),

            // Asia / Oceanía
            ["Asia/Dubai"] = ("GST", null),
            ["Asia/Kolkata"] = ("IST", null),
            ["Asia/Singapore"] = ("SGT", null),
            ["Asia/Shanghai"] = ("CST", null),
            ["Asia/Tokyo"] = ("JST", null),
            ["Asia/Seoul"] = ("KST", null),
            ["Australia/Sydney"] = ("AEST", "AEDT"),
            ["Pacific/Auckland"] = ("NZST", "NZDT"),

            // Referencia
            ["UTC"] = ("UTC", null),
        };

    /// <summary>"EDT", "CLST", "JST"... Empty when the zone is not in the table.</summary>
    public static string Abbreviation(string tzId, DateTimeOffset instant)
    {
        if (!Abbreviations.TryGetValue(tzId, out var names)) return string.Empty;
        if (names.Daylight is null) return names.Standard;
        return Zone(tzId).IsDaylightSavingTime(instant) ? names.Daylight : names.Standard;
    }

    /// <summary>Short tz name from the OS, e.g. "Chile Standard Time"; used as a tooltip fallback.</summary>
    public static string ZoneDisplayName(string tzId) => Zone(tzId).DisplayName;

    public static string FormatTime(DateTimeOffset local) => local.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"vie 20 nov" — weekday included because the timeline spans midnight.</summary>
    public static string FormatWeekdayDate(DateTimeOffset local)
        => local.ToString("ddd d MMM", CultureInfo.CurrentCulture);

    /// <summary>"VIE 20" for the day chips.</summary>
    public static string FormatDayChip(DateOnly date)
        => date.ToDateTime(TimeOnly.MinValue).ToString("ddd d", CultureInfo.CurrentCulture).ToUpper(CultureInfo.CurrentCulture);

    /// <summary>Calendar date of an instant in a given zone.</summary>
    public static DateOnly LocalDate(DateTimeOffset instant, string tzId)
        => DateOnly.FromDateTime(InZone(instant, tzId).DateTime);

    /// <summary>Wall-clock date + time in a zone, DST-aware.</summary>
    public static DateTimeOffset WallClock(string tzId, DateOnly date, TimeSpan timeOfDay)
    {
        var naive = date.ToDateTime(TimeOnly.MinValue).Add(timeOfDay);
        var offset = Zone(tzId).GetUtcOffset(naive);
        return new DateTimeOffset(naive, offset);
    }

    /// <summary>Midnight starting a local day — the anchor of every timeline row.</summary>
    public static DateTimeOffset StartOfDay(string tzId, DateOnly date)
        => WallClock(tzId, date, TimeSpan.Zero);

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
