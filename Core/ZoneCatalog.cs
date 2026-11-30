namespace MonkiClock.Core;

/// <summary>A city + its IANA time zone. IANA ids work on Windows since .NET 6.</summary>
/// <remarks>
/// Cities are identified by the pair (name, zone), never by the zone alone: the whole point of
/// this app is showing several cities that read the same clock side by side, so Miami and
/// Nueva York are two different rows even though both are America/New_York.
/// </remarks>
public sealed record CityZone(string City, string TzId);

/// <summary>One group of the "+ Agregar" menu: a US time zone and the cities that read it.</summary>
public sealed record ZoneGroup(string Label, IReadOnlyList<CityZone> Cities);

/// <summary>
/// The offline catalog: Santiago de Chile and the cities of the United States, nothing else.
/// No network, no database — the OS ships the tz rules and .NET exposes them. Cities are grouped
/// by time zone because that is the only difference between them: adding Houston and Dallas makes
/// sense when you want to watch both, even though they share an hour.
/// </summary>
public static class ZoneCatalog
{
    public const string Santiago = "America/Santiago";

    private static readonly IReadOnlyList<CityZone> Chile = new CityZone[]
    {
        new("Santiago", Santiago),
    };

    // USA — the whole point of the app.
    private static readonly IReadOnlyList<CityZone> Este = new CityZone[]
    {
        new("Nueva York", "America/New_York"),
        new("Boston", "America/New_York"),
        new("Filadelfia", "America/New_York"),
        new("Washington", "America/New_York"),
        new("Baltimore", "America/New_York"),
        new("Detroit", "America/New_York"),
        new("Charlotte", "America/New_York"),
        new("Atlanta", "America/New_York"),
        new("Orlando", "America/New_York"),
        new("Tampa", "America/New_York"),
        new("Miami", "America/New_York"),
        new("Cleveland", "America/New_York"),
        new("Buffalo", "America/New_York"),
        new("Providence", "America/New_York"),
        new("Richmond", "America/New_York"),
        new("Jacksonville", "America/New_York"),
    };

    private static readonly IReadOnlyList<CityZone> Central = new CityZone[]
    {
        new("Chicago", "America/Chicago"),
        new("Houston", "America/Chicago"),
        new("Dallas", "America/Chicago"),
        new("San Antonio", "America/Chicago"),
        new("Austin", "America/Chicago"),
        new("Minneapolis", "America/Chicago"),
        new("Kansas City", "America/Chicago"),
        new("St. Louis", "America/Chicago"),
        new("New Orleans", "America/Chicago"),
        new("Milwaukee", "America/Chicago"),
        new("Oklahoma City", "America/Chicago"),
        new("Memphis", "America/Chicago"),
        new("Nashville", "America/Chicago"),
        new("Indianapolis", "America/Chicago"),
        new("Omaha", "America/Chicago"),
        new("Wichita", "America/Chicago"),
    };

    private static readonly IReadOnlyList<CityZone> Montana = new CityZone[]
    {
        new("Denver", "America/Denver"),
        new("Salt Lake City", "America/Denver"),
        new("Albuquerque", "America/Denver"),
        new("Boise", "America/Denver"),
        new("Billings", "America/Denver"),
        new("Cheyenne", "America/Denver"),
    };

    private static readonly IReadOnlyList<CityZone> ArizonaZone = new CityZone[]
    {
        new("Phoenix", "America/Phoenix"),
        new("Tucson", "America/Phoenix"),
    };

    private static readonly IReadOnlyList<CityZone> Pacifico = new CityZone[]
    {
        new("Los Ángeles", "America/Los_Angeles"),
        new("San Diego", "America/Los_Angeles"),
        new("San Francisco", "America/Los_Angeles"),
        new("San José", "America/Los_Angeles"),
        new("Sacramento", "America/Los_Angeles"),
        new("Seattle", "America/Los_Angeles"),
        new("Portland", "America/Los_Angeles"),
        new("Las Vegas", "America/Los_Angeles"),
        new("Fresno", "America/Los_Angeles"),
    };

    private static readonly IReadOnlyList<CityZone> Alaska = new CityZone[]
    {
        new("Anchorage", "America/Anchorage"),
        new("Fairbanks", "America/Anchorage"),
        new("Juneau", "America/Anchorage"),
        new("Adak", "America/Adak"),
    };

    private static readonly IReadOnlyList<CityZone> Hawaii = new CityZone[]
    {
        new("Honolulu", "Pacific/Honolulu"),
        new("Hilo", "Pacific/Honolulu"),
    };

    private static readonly IReadOnlyList<ZoneGroup> ZoneGroups = new ZoneGroup[]
    {
        new("Zona Este", Este),
        new("Zona Central", Central),
        new("Zona de Montaña", Montana),
        new("Arizona", ArizonaZone),
        new("Zona del Pacífico", Pacifico),
        new("Alaska", Alaska),
        new("Hawái", Hawaii),
    };

    /// <summary>Santiago first, then every US city, in menu order.</summary>
    public static IReadOnlyList<CityZone> All { get; } = Chile
        .Concat(Este).Concat(Central).Concat(Montana).Concat(ArizonaZone)
        .Concat(Pacifico).Concat(Alaska).Concat(Hawaii)
        .ToList();

    /// <summary>The "+ Agregar" menu, grouped by US time zone.</summary>
    public static IReadOnlyList<ZoneGroup> Groups => ZoneGroups;

    public static CityZone SantiagoCity => Chile[0];

    private static readonly Dictionary<string, CityZone> ByTz =
        All.GroupBy(c => c.TzId).ToDictionary(g => g.Key, g => g.First());

    /// <summary>"Santiago" — labels carry no country: the app only shows Chile and the US.</summary>
    public static string DisplayName(CityZone city) => city.City;

    /// <summary>Name for a zone that is not in the catalog (a city carried over from an old file).</summary>
    public static string CityNameFor(string tzId) =>
        ByTz.TryGetValue(tzId, out var c) ? c.City : Describe(tzId).City;

    public static CityZone Get(string tzId) =>
        ByTz.TryGetValue(tzId, out var c) ? c : Describe(tzId);

    /// <summary>
    /// Fallback for an id that only exists as an id: "Europe/Berlin" becomes city "Berlin", so
    /// nothing ever shows up as a raw identifier.
    /// </summary>
    public static CityZone Describe(string tzId)
    {
        var slash = tzId.IndexOf('/');
        if (slash <= 0) return new CityZone(tzId, tzId);

        var city = tzId[(slash + 1)..].Replace('_', ' ');
        var last = city.LastIndexOf('/');
        if (last >= 0) city = city[(last + 1)..]; // America/Argentina/Buenos_Aires -> Buenos Aires

        return new CityZone(city, tzId);
    }
}
