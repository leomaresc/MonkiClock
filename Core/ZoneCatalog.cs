namespace MonkiClock.Core;

/// <summary>A city + its IANA time zone. IANA ids work on Windows since .NET 6.</summary>
public sealed record CityZone(string City, string CountryCode, string TzId);

/// <summary>
/// Offline catalog. No network, no database — the OS ships the tz rules and .NET exposes them.
/// Ordered roughly by relevance for this user: Chile first, then US (remote work), then the rest.
/// </summary>
public static class ZoneCatalog
{
    public const string Santiago = "America/Santiago";

    public static readonly IReadOnlyList<CityZone> All = new CityZone[]
    {
        // Chile
        new("Santiago", "CL", "America/Santiago"),
        new("Punta Arenas", "CL", "America/Punta_Arenas"),
        new("Isla de Pascua", "CL", "Pacific/Easter"),

        // USA — the main use case
        new("Nueva York", "US", "America/New_York"),
        new("Chicago", "US", "America/Chicago"),
        new("Denver", "US", "America/Denver"),
        new("Los Ángeles", "US", "America/Los_Angeles"),
        new("Anchorage", "US", "America/Anchorage"),
        new("Honolulu", "US", "Pacific/Honolulu"),
        new("Phoenix", "US", "America/Phoenix"),

        // LatAm
        new("Ciudad de México", "MX", "America/Mexico_City"),
        new("Bogotá", "CO", "America/Bogota"),
        new("Lima", "PE", "America/Lima"),
        new("Buenos Aires", "AR", "America/Argentina/Buenos_Aires"),
        new("São Paulo", "BR", "America/Sao_Paulo"),

        // Europa
        new("Madrid", "ES", "Europe/Madrid"),
        new("Londres", "GB", "Europe/London"),
        new("París", "FR", "Europe/Paris"),
        new("Berlín", "DE", "Europe/Berlin"),
        new("Ámsterdam", "NL", "Europe/Amsterdam"),
        new("Lisboa", "PT", "Europe/Lisbon"),
        new("Moscú", "RU", "Europe/Moscow"),

        // Asia / Oceanía
        new("Dubái", "AE", "Asia/Dubai"),
        new("India", "IN", "Asia/Kolkata"),
        new("Singapur", "SG", "Asia/Singapore"),
        new("Shanghái", "CN", "Asia/Shanghai"),
        new("Tokio", "JP", "Asia/Tokyo"),
        new("Seúl", "KR", "Asia/Seoul"),
        new("Sídney", "AU", "Australia/Sydney"),
        new("Auckland", "NZ", "Pacific/Auckland"),

        // Referencia
        new("UTC", "XX", "UTC"),
    };

    private static readonly Dictionary<string, CityZone> ByTz =
        All.GroupBy(c => c.TzId).ToDictionary(g => g.Key, g => g.First());

    private static readonly Dictionary<string, string> CountryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CL"] = "Chile",
        ["US"] = "Estados Unidos",
        ["MX"] = "México",
        ["CO"] = "Colombia",
        ["PE"] = "Perú",
        ["AR"] = "Argentina",
        ["BR"] = "Brasil",
        ["ES"] = "España",
        ["GB"] = "Reino Unido",
        ["FR"] = "Francia",
        ["DE"] = "Alemania",
        ["NL"] = "Países Bajos",
        ["PT"] = "Portugal",
        ["RU"] = "Rusia",
        ["AE"] = "Emiratos Árabes Unidos",
        ["IN"] = "India",
        ["SG"] = "Singapur",
        ["CN"] = "China",
        ["JP"] = "Japón",
        ["KR"] = "Corea del Sur",
        ["AU"] = "Australia",
        ["NZ"] = "Nueva Zelanda",
        ["XX"] = "UTC",
    };

    public static string CountryName(string code) =>
        CountryNames.TryGetValue(code, out var name) ? name : code;

    /// <summary>"Santiago, Chile" — as shown in the origin field.</summary>
    public static string DisplayName(CityZone city) =>
        city.CountryCode == "XX" ? city.City : $"{city.City}, {CountryName(city.CountryCode)}";

    public static CityZone Get(string tzId) =>
        ByTz.TryGetValue(tzId, out var c) ? c : new CityZone(tzId, "XX", tzId);
}
