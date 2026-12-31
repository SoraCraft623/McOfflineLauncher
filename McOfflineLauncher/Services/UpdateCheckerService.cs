using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace McOfflineLauncher.Services;

public sealed record UpdateCheckResult(
    bool HasUpdate,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseUrl,
    string ReleaseTitle);

public sealed class UpdateCheckerService : IDisposable
{
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/SoraCraft623/McOfflineLauncher/releases/latest";
    public const string ReleasesPageUrl = "https://github.com/SoraCraft623/McOfflineLauncher/releases";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public UpdateCheckerService(HttpClient? httpClient = null)
    {
        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("McOfflineLauncher/1.3.0 (https://github.com/SoraCraft623/McOfflineLauncher)");
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            _ownsHttp = true;
        }
    }

    public static string GetCurrentAppVersion()
    {
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        if (ver is null)
        {
            return "1.3.0";
        }
        return $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
    }

    public async Task<UpdateCheckResult?> CheckForUpdateAsync(
        string? currentVersionOverride = null,
        CancellationToken cancellationToken = default)
    {
        string currentStr = string.IsNullOrWhiteSpace(currentVersionOverride)
            ? GetCurrentAppVersion()
            : currentVersionOverride.Trim();

        try
        {
            using var resp = await _http.GetAsync(LatestReleaseApiUrl, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            string json = await resp.Content.ReadAsStringAsync(cancellationToken);
            var release = JsonSerializer.Deserialize<GitHubReleaseDto>(json, JsonOptions);
            if (release is null || release.Draft || release.Prerelease || string.IsNullOrWhiteSpace(release.TagName))
            {
                return null;
            }

            string latestClean = NormalizeVersionString(release.TagName);
            bool hasUpdate = IsNewerVersion(currentStr, latestClean);
            string url = string.IsNullOrWhiteSpace(release.HtmlUrl) ? ReleasesPageUrl : release.HtmlUrl.Trim();
            string title = string.IsNullOrWhiteSpace(release.Name) ? release.TagName.Trim() : release.Name.Trim();

            return new UpdateCheckResult(hasUpdate, NormalizeVersionString(currentStr), latestClean, url, title);
        }
        catch
        {
            // Pure offline friendly: silently ignore network errors or timeouts
            return null;
        }
    }

    public static bool IsNewerVersion(string currentVersion, string candidateVersion)
    {
        if (!TryParseSemVer(currentVersion, out var cur) || !TryParseSemVer(candidateVersion, out var cand))
        {
            return false;
        }

        return cand > cur;
    }

    public static string NormalizeVersionString(string raw)
    {
        string trimmed = (raw ?? string.Empty).Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
        {
            trimmed = trimmed[1..];
        }

        int plusIdx = trimmed.IndexOf('+');
        if (plusIdx >= 0)
        {
            trimmed = trimmed[..plusIdx];
        }

        int dashIdx = trimmed.IndexOf('-');
        if (dashIdx >= 0)
        {
            trimmed = trimmed[..dashIdx];
        }

        return trimmed.Trim();
    }

    private static bool TryParseSemVer(string raw, out Version version)
    {
        string clean = NormalizeVersionString(raw);
        if (Version.TryParse(clean, out var parsed))
        {
            version = new Version(
                Math.Max(0, parsed.Major),
                Math.Max(0, parsed.Minor),
                Math.Max(0, parsed.Build),
                Math.Max(0, parsed.Revision));
            return true;
        }

        version = new Version(0, 0, 0, 0);
        return false;
    }

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }

    private sealed class GitHubReleaseDto
    {
        [JsonPropertyName("tag_name")]
        public string TagName { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("html_url")]
        public string HtmlUrl { get; set; } = string.Empty;

        [JsonPropertyName("draft")]
        public bool Draft { get; set; }

        [JsonPropertyName("prerelease")]
        public bool Prerelease { get; set; }
    }
}
