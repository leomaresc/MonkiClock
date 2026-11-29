using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MonkiClock.Core;

/// <summary>The <c>manifest.json</c> attached to a GitHub release.</summary>
public sealed class UpdateManifest
{
    public string Version { get; set; } = "";
    public string Url { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string? Notes { get; set; }
}

/// <summary>A release newer than ours, with everything needed to fetch and verify it.</summary>
public sealed record UpdateInfo(Version Version, string Url, string Sha256, string? Notes);

/// <summary>
/// Looks for new releases on GitHub and downloads them. Everything is best-effort: no network,
/// a missing release or an unreadable manifest all mean "we are up to date" and never an error —
/// this app must keep working with the cable unplugged.
/// </summary>
public static class UpdateChecker
{
    /// <summary>
    /// The asset of the newest release. This URL redirects straight to the file, so there is no
    /// REST call, no token and no rate limit: a single GET each time we ask.
    /// <c>MONKICLOCK_UPDATE_URL</c> overrides it (tests, and anyone hosting releases elsewhere).
    /// </summary>
    public static string ManifestUrl { get; } =
        Environment.GetEnvironmentVariable("MONKICLOCK_UPDATE_URL") is { Length: > 0 } custom
            ? custom
            : "https://github.com/leomaresc/MonkiClock/releases/latest/download/manifest.json";

    /// <summary>This build's version, from the assembly (set by <c>Version</c> in the csproj).</summary>
    public static Version Current { get; } =
        typeof(UpdateChecker).Assembly.GetName().Version ?? new Version(0, 0);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    static UpdateChecker()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("MonkiClock/" + Current);
    }

    /// <summary>Returns the update, or null when current, offline, or there is nothing to read.</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await Http.GetAsync(ManifestUrl, HttpCompletionOption.ResponseHeadersRead, ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                Diag.Trace("UpdateChecker: todavia no hay releases publicados");
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                Diag.Trace($"UpdateChecker: manifest {(int)response.StatusCode}");
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var manifest = await JsonSerializer.DeserializeAsync(stream, UpdateJsonContext.Default.UpdateManifest, ct);

            if (manifest is null || !Version.TryParse(manifest.Version, out var version))
            {
                Diag.Trace("UpdateChecker: manifest ilegible");
                return null;
            }

            if (version <= Current)
            {
                Diag.Trace($"UpdateChecker: al dia ({Current})");
                return null;
            }

            Diag.Trace($"UpdateChecker: disponible {version} (actual {Current})");
            return new UpdateInfo(version, manifest.Url, manifest.Sha256, manifest.Notes);
        }
        catch (OperationCanceledException)
        {
            Diag.Trace("UpdateChecker: timeout o sin red");
            return null;
        }
        catch (Exception ex)
        {
            // Offline is a normal state, not a failure worth reporting to the user.
            Diag.Trace($"UpdateChecker: {ex.GetType().Name}");
            return null;
        }
    }

    /// <summary>
    /// Downloads into %TEMP% and checks the SHA-256 while copying (nothing is executed unless the
    /// hash matches). Returns null if the download or the check fails.
    /// </summary>
    public static async Task<string?> DownloadAsync(UpdateInfo info, CancellationToken ct = default)
    {
        var path = Path.Combine(Path.GetTempPath(), $"MonkiClock-{info.Version}.exe");

        try
        {
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            using (var response = await Http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                if (!response.IsSuccessStatusCode)
                {
                    Diag.Trace($"UpdateChecker: descarga {(int)response.StatusCode}");
                    return null;
                }

                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    sha.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), ct);
                }
            }

            var actual = Convert.ToHexString(sha.GetHashAndReset());
            if (!string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                Diag.Trace($"UpdateChecker: sha256 no coincide ({actual})");
                Delete(path);
                return null;
            }

            Diag.Trace($"UpdateChecker: descargado y verificado -> {path}");
            return path;
        }
        catch (OperationCanceledException)
        {
            Diag.Trace("UpdateChecker: descarga timeout o sin red");
            Delete(path);
            return null;
        }
        catch (Exception ex)
        {
            Diag.Trace($"UpdateChecker: descarga {ex.GetType().Name}");
            Delete(path);
            return null;
        }
    }

    private static void Delete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // A leftover in %TEMP% is not worth failing over.
        }
    }
}

/// <summary>Source-generated JSON: reflection is unavailable under Native AOT.</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(UpdateManifest))]
internal partial class UpdateJsonContext : JsonSerializerContext;
