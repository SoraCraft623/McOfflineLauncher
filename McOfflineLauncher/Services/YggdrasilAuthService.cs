using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using McOfflineLauncher.Models;

namespace McOfflineLauncher.Services;

public sealed class YggdrasilAuthException(string message, Exception? inner = null)
    : Exception(message, inner);

/// <summary>
/// Open-standard Yggdrasil third-party authentication service (authlib-injector compatible,
/// e.g. LittleSkin / Blessing Skin / self-hosted Yggdrasil servers).
/// Never stores plaintext passwords; supports ALI API auto-discovery, token validation/refresh,
/// and SHA-256 verified open-source authlib-injector.jar provisioning.
/// </summary>
public sealed class YggdrasilAuthService : IDisposable
{
    public const string DefaultPresetApiUrl = "https://littleskin.cn/api/yggdrasil";

    private static readonly string[] AuthlibInjectorLatestUrls =
    [
        "https://authlib-injector.yushi.moe/artifact/latest.json",
        "https://bmclapi2.bangbang93.com/mirrors/authlib-injector/artifact/latest.json"
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public YggdrasilAuthService(HttpClient? httpClient = null)
    {
        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("McOfflineLauncher/1.3.0 (https://github.com/SoraCraft623/McOfflineLauncher)");
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            _ownsHttp = true;
        }
    }

    public static string NormalizeInputUrl(string rawUrl)
    {
        string trimmed = (rawUrl ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new YggdrasilAuthException("请输入外置登录服务器地址（例如 https://littleskin.cn/api/yggdrasil）。");
        }

        if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "https://" + trimmed;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new YggdrasilAuthException($"无效的外置登录服务器地址：{rawUrl}");
        }

        return trimmed.TrimEnd('/');
    }

    public async Task<(string ApiRoot, string ServerName, string PrefetchedMetaBase64)> ResolveApiRootAsync(
        string rawUrl,
        CancellationToken cancellationToken = default)
    {
        string url = NormalizeInputUrl(rawUrl);

        using var initialResp = await _http.GetAsync(url, cancellationToken);
        if (initialResp.Headers.TryGetValues("X-Authlib-Injector-API-Location", out var aliValues))
        {
            string? ali = aliValues.FirstOrDefault()?.Trim();
            if (!string.IsNullOrWhiteSpace(ali))
            {
                if (Uri.TryCreate(new Uri(url + "/"), ali, out var resolvedUri))
                {
                    string resolvedUrl = resolvedUri.ToString().TrimEnd('/');
                    if (!string.Equals(resolvedUrl, url, StringComparison.OrdinalIgnoreCase))
                    {
                        url = resolvedUrl;
                        using var metaResp = await _http.GetAsync(url, cancellationToken);
                        metaResp.EnsureSuccessStatusCode();
                        string redirectedJson = await metaResp.Content.ReadAsStringAsync(cancellationToken);
                        return ParseMetadata(url, redirectedJson);
                    }
                }
            }
        }

        if (!initialResp.IsSuccessStatusCode)
        {
            throw new YggdrasilAuthException($"无法连接外置登录服务器（HTTP {(int)initialResp.StatusCode}）：{url}");
        }

        string metaJson = await initialResp.Content.ReadAsStringAsync(cancellationToken);
        return ParseMetadata(url, metaJson);
    }

    private static (string ApiRoot, string ServerName, string PrefetchedMetaBase64) ParseMetadata(string apiRoot, string json)
    {
        string serverName = new Uri(apiRoot).Host;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("meta", out var meta) &&
                meta.ValueKind == JsonValueKind.Object &&
                meta.TryGetProperty("serverName", out var nameProp) &&
                nameProp.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(nameProp.GetString()))
            {
                serverName = nameProp.GetString()!.Trim();
            }
        }
        catch
        {
            // Keep host fallback if metadata JSON is minimal
        }

        string base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        return (apiRoot, serverName, base64);
    }

    public async Task<YggdrasilSession> AuthenticateAsync(
        string rawApiUrl,
        string username,
        string password,
        string? existingClientToken = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new YggdrasilAuthException("请输入账号或邮箱。");
        }

        if (string.IsNullOrEmpty(password))
        {
            throw new YggdrasilAuthException("请输入密码。");
        }

        var (apiRoot, serverName, prefetchedBase64) = await ResolveApiRootAsync(rawApiUrl, cancellationToken);
        string clientToken = string.IsNullOrWhiteSpace(existingClientToken)
            ? Guid.NewGuid().ToString("N")
            : existingClientToken.Trim();

        var payload = new
        {
            agent = new { name = "Minecraft", version = 1 },
            username = username.Trim(),
            password,
            clientToken,
            requestUser = false
        };

        string endpoint = $"{apiRoot}/authserver/authenticate";
        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var resp = await _http.PostAsync(endpoint, content, cancellationToken);
        string body = await resp.Content.ReadAsStringAsync(cancellationToken);

        if (!resp.IsSuccessStatusCode)
        {
            throw new YggdrasilAuthException(ExtractErrorMessage(body, (int)resp.StatusCode));
        }

        var auth = JsonSerializer.Deserialize<AuthResponseDto>(body, JsonOptions)
            ?? throw new YggdrasilAuthException("外置登录服务器返回了无法解析的响应。");

        if (string.IsNullOrWhiteSpace(auth.AccessToken))
        {
            throw new YggdrasilAuthException("登录响应缺少 accessToken。");
        }

        var profiles = (auth.AvailableProfiles ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p.Id) && !string.IsNullOrWhiteSpace(p.Name))
            .Select(p => new YggdrasilProfile { Id = p.Id.Trim(), Name = p.Name.Trim() })
            .ToList();

        var selected = auth.SelectedProfile is not null &&
                       !string.IsNullOrWhiteSpace(auth.SelectedProfile.Id) &&
                       !string.IsNullOrWhiteSpace(auth.SelectedProfile.Name)
            ? new YggdrasilProfile { Id = auth.SelectedProfile.Id.Trim(), Name = auth.SelectedProfile.Name.Trim() }
            : profiles.FirstOrDefault();

        if (selected is null)
        {
            throw new YggdrasilAuthException("该外置登录账号下尚未创建任何游戏角色，请先前往皮肤站创建角色。");
        }

        if (!profiles.Any(p => string.Equals(p.Id, selected.Id, StringComparison.OrdinalIgnoreCase)))
        {
            profiles.Insert(0, selected);
        }

        return new YggdrasilSession
        {
            ApiUrl = apiRoot,
            ServerName = serverName,
            PrefetchedMetaBase64 = prefetchedBase64,
            Username = username.Trim(),
            AccessToken = auth.AccessToken.Trim(),
            ClientToken = string.IsNullOrWhiteSpace(auth.ClientToken) ? clientToken : auth.ClientToken.Trim(),
            SelectedProfileId = selected.Id,
            SelectedProfileName = selected.Name,
            AvailableProfiles = profiles
        };
    }

    public async Task<YggdrasilSession> SwitchProfileAsync(
        YggdrasilSession session,
        YggdrasilProfile targetProfile,
        CancellationToken cancellationToken = default)
    {
        if (session is null || !session.IsLoggedIn)
        {
            throw new YggdrasilAuthException("当前未登录外置账号。");
        }

        if (string.Equals(session.SelectedProfileId, targetProfile.Id, StringComparison.OrdinalIgnoreCase))
        {
            return session;
        }

        var payload = new
        {
            accessToken = session.AccessToken,
            clientToken = session.ClientToken,
            selectedProfile = new { id = targetProfile.Id, name = targetProfile.Name }
        };

        string endpoint = $"{session.ApiUrl.TrimEnd('/')}/authserver/refresh";
        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var resp = await _http.PostAsync(endpoint, content, cancellationToken);
        string body = await resp.Content.ReadAsStringAsync(cancellationToken);

        if (!resp.IsSuccessStatusCode)
        {
            throw new YggdrasilAuthException(ExtractErrorMessage(body, (int)resp.StatusCode));
        }

        var refreshed = JsonSerializer.Deserialize<AuthResponseDto>(body, JsonOptions);
        if (refreshed is null || string.IsNullOrWhiteSpace(refreshed.AccessToken))
        {
            throw new YggdrasilAuthException("切换角色失败：服务器未返回有效令牌。");
        }

        session.AccessToken = refreshed.AccessToken.Trim();
        if (!string.IsNullOrWhiteSpace(refreshed.ClientToken))
        {
            session.ClientToken = refreshed.ClientToken.Trim();
        }
        session.SelectedProfileId = targetProfile.Id;
        session.SelectedProfileName = targetProfile.Name;
        return session;
    }

    public async Task<bool> ValidateOrRefreshAsync(
        YggdrasilSession session,
        CancellationToken cancellationToken = default)
    {
        if (session is null || !session.IsLoggedIn)
        {
            return false;
        }

        string apiRoot = session.ApiUrl.TrimEnd('/');
        try
        {
            var validatePayload = new { accessToken = session.AccessToken, clientToken = session.ClientToken };
            using var valContent = new StringContent(JsonSerializer.Serialize(validatePayload), Encoding.UTF8, "application/json");
            using var valResp = await _http.PostAsync($"{apiRoot}/authserver/validate", valContent, cancellationToken);
            if (valResp.IsSuccessStatusCode)
            {
                return true;
            }

            // Token expired -> try silent refresh
            var refreshPayload = new { accessToken = session.AccessToken, clientToken = session.ClientToken };
            using var refContent = new StringContent(JsonSerializer.Serialize(refreshPayload), Encoding.UTF8, "application/json");
            using var refResp = await _http.PostAsync($"{apiRoot}/authserver/refresh", refContent, cancellationToken);
            if (!refResp.IsSuccessStatusCode)
            {
                return false;
            }

            string body = await refResp.Content.ReadAsStringAsync(cancellationToken);
            var refreshed = JsonSerializer.Deserialize<AuthResponseDto>(body, JsonOptions);
            if (refreshed is null || string.IsNullOrWhiteSpace(refreshed.AccessToken))
            {
                return false;
            }

            session.AccessToken = refreshed.AccessToken.Trim();
            if (!string.IsNullOrWhiteSpace(refreshed.ClientToken))
            {
                session.ClientToken = refreshed.ClientToken.Trim();
            }
            return true;
        }
        catch
        {
            // Keep existing token if offline/temporary timeout so user isn't blocked unexpectedly
            return true;
        }
    }

    public async Task SignOutAsync(YggdrasilSession? session, CancellationToken cancellationToken = default)
    {
        if (session is null || string.IsNullOrWhiteSpace(session.ApiUrl) || string.IsNullOrWhiteSpace(session.AccessToken))
        {
            return;
        }

        try
        {
            var payload = new { accessToken = session.AccessToken, clientToken = session.ClientToken };
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var _ = await _http.PostAsync($"{session.ApiUrl.TrimEnd('/')}/authserver/invalidate", content, cancellationToken);
        }
        catch
        {
            // Best-effort remote invalidation; local logout always succeeds
        }
    }

    public static string GetDefaultAuthlibInjectorPath(string? baseDirectory = null)
    {
        string root = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;
        return Path.Combine(root, "runtime", "authlib-injector.jar");
    }

    public async Task<string> EnsureAuthlibInjectorAsync(
        string? customJarPath = null,
        string? targetDirectoryOverride = null,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(customJarPath) && File.Exists(customJarPath))
        {
            return Path.GetFullPath(customJarPath);
        }

        string targetPath = GetDefaultAuthlibInjectorPath(targetDirectoryOverride);
        if (File.Exists(targetPath) && new FileInfo(targetPath).Length > 1024)
        {
            return targetPath;
        }

        progress?.Report("正在获取开源组件 authlib-injector 最新版本信息...");

        AuthlibArtifactDto? artifact = null;
        foreach (string metaUrl in AuthlibInjectorLatestUrls)
        {
            try
            {
                using var metaResp = await _http.GetAsync(metaUrl, cancellationToken);
                if (!metaResp.IsSuccessStatusCode)
                {
                    continue;
                }

                string json = await metaResp.Content.ReadAsStringAsync(cancellationToken);
                var parsed = JsonSerializer.Deserialize<AuthlibArtifactDto>(json, JsonOptions);
                if (parsed is not null && !string.IsNullOrWhiteSpace(parsed.DownloadUrl))
                {
                    artifact = parsed;
                    break;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Try fallback mirror
            }
        }

        if (artifact is null || string.IsNullOrWhiteSpace(artifact.DownloadUrl))
        {
            throw new YggdrasilAuthException("无法自动下载 authlib-injector.jar，请检查网络或手动浏览指定本地 authlib-injector.jar。");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        string partPath = targetPath + ".part";

        try
        {
            progress?.Report($"正在下载 authlib-injector v{artifact.Version}...");
            using var resp = await _http.GetAsync(artifact.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            resp.EnsureSuccessStatusCode();

            await using var netStream = await resp.Content.ReadAsStreamAsync(cancellationToken);
            using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            await using (var fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await netStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    sha256.AppendData(buffer, 0, read);
                }
            }

            if (artifact.Checksums is not null &&
                artifact.Checksums.TryGetValue("sha256", out string? expectedSha256) &&
                !string.IsNullOrWhiteSpace(expectedSha256))
            {
                string actual = Convert.ToHexString(sha256.GetHashAndReset()).ToLowerInvariant();
                if (!string.Equals(actual, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    throw new YggdrasilAuthException("authlib-injector.jar SHA-256 校验失败，已中止下载。");
                }
            }

            File.Move(partPath, targetPath, overwrite: true);
            progress?.Report($"authlib-injector v{artifact.Version} 已就绪。");
            return targetPath;
        }
        finally
        {
            try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
        }
    }

    private static string ExtractErrorMessage(string body, int statusCode)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("errorMessage", out var msg) &&
                msg.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(msg.GetString()))
            {
                return $"认证失败（HTTP {statusCode}）：{msg.GetString()}";
            }
        }
        catch
        {
        }

        return $"外置登录认证失败（HTTP {statusCode}），请检查账号密码或服务器地址。";
    }

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }

    private sealed class AuthResponseDto
    {
        [JsonPropertyName("accessToken")]
        public string AccessToken { get; set; } = string.Empty;

        [JsonPropertyName("clientToken")]
        public string ClientToken { get; set; } = string.Empty;

        [JsonPropertyName("selectedProfile")]
        public ProfileDto? SelectedProfile { get; set; }

        [JsonPropertyName("availableProfiles")]
        public List<ProfileDto>? AvailableProfiles { get; set; }
    }

    private sealed class ProfileDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;
    }

    private sealed class AuthlibArtifactDto
    {
        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        [JsonPropertyName("download_url")]
        public string DownloadUrl { get; set; } = string.Empty;

        [JsonPropertyName("checksums")]
        public Dictionary<string, string>? Checksums { get; set; }
    }
}
