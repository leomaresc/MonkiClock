using System.Text.Json;
using System.Text.Json.Serialization;

namespace MonkiClock.Core;

/// <summary>One row of the list: a city name and the zone it reads.</summary>
/// <remarks>
/// Stored as an object, but <see cref="CityRefConverter"/> also accepts the bare zone id that
/// older files used, so an existing settings.json migrates on read instead of being quarantined
/// as corrupt. The name matters: two cities may share a zone and still both be on the list.
/// </remarks>
[JsonConverter(typeof(CityRefConverter))]
public sealed class CityRef
{
    public string City { get; set; } = "";
    public string TzId { get; set; } = "";

    public CityRef() { }

    public CityRef(string city, string tzId)
    {
        City = city;
        TzId = tzId;
    }

    public CityZone ToZone() => new(City, TzId);

    public bool Matches(CityZone zone) => City == zone.City && TzId == zone.TzId;

    public override string ToString() => $"{City} ({TzId})";
}

/// <summary>Reads {"City","TzId"} objects and the legacy "America/New_York" strings alike.</summary>
public sealed class CityRefConverter : JsonConverter<CityRef>
{
    public override CityRef Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                return new CityRef();

            case JsonTokenType.String:
            {
                var tz = reader.GetString() ?? "";
                return new CityRef(ZoneCatalog.CityNameFor(tz), tz);
            }

            case JsonTokenType.StartObject:
            {
                string city = "", tz = "";
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    if (reader.TokenType != JsonTokenType.PropertyName) { reader.Skip(); continue; }

                    var name = reader.GetString();
                    reader.Read(); // move onto the value
                    if (name == "TzId") tz = reader.GetString() ?? "";
                    else if (name == "City") city = reader.GetString() ?? "";
                    else reader.Skip();
                }

                if (city.Length == 0 && tz.Length > 0) city = ZoneCatalog.CityNameFor(tz);
                return new CityRef(city, tz);
            }

            default:
                throw new JsonException($"Se esperaba una ciudad y llegó {reader.TokenType}.");
        }
    }

    public override void Write(Utf8JsonWriter writer, CityRef value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("City", value.City);
        writer.WriteString("TzId", value.TzId);
        writer.WriteEndObject();
    }
}

/// <summary>User preferences. Persisted as JSON under %APPDATA%\MonkiClock.</summary>
public sealed class AppSettings
{
    /// <summary>Rows on the list, in order. Cities that share an hour can both be here.</summary>
    public List<CityRef> Pinned { get; set; } = new()
    {
        new("Santiago", ZoneCatalog.Santiago),
        new("Nueva York", "America/New_York"),
        new("Chicago", "America/Chicago"),
        new("Denver", "America/Denver"),
        new("Phoenix", "America/Phoenix"),
        new("Los Ángeles", "America/Los_Angeles"),
        new("Anchorage", "America/Anchorage"),
        new("Adak", "America/Adak"),
        new("Honolulu", "Pacific/Honolulu"),
    };

    /// <summary>The row every other city is converted from — city + zone, not zone alone.</summary>
    public CityRef Origin { get; set; } = new("Santiago", ZoneCatalog.Santiago);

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
            if (loaded is not null && loaded.Pinned.Count > 0)
            {
                loaded.Origin ??= new CityRef("Santiago", ZoneCatalog.Santiago);
                return loaded;
            }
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
