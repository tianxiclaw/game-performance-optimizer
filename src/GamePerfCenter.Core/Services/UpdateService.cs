using System.Net.Http.Headers;
using System.Text.Json;
using GamePerfCenter.Core.Infrastructure;

namespace GamePerfCenter.Core.Services;

public sealed class ReleaseInfo
{
    public string Tag { get; init; } = "";
    public string Name { get; init; } = "";
    public string Url { get; init; } = "";
    public string Notes { get; init; } = "";
    public DateTimeOffset? PublishedAt { get; init; }
}

public sealed class UpdateCheckResult
{
    public bool HasUpdate { get; init; }
    public string CurrentVersion { get; init; } = "";
    public ReleaseInfo? Release { get; init; }
}

/// <summary>
/// 版本更新检查：只读取 GitHub Releases 的公开信息，不下载、不安装。
/// 业务逻辑放在 Core，界面只负责展示与打开链接。
/// </summary>
public static class UpdateService
{
    public const string Repository = "tianxiclaw/game-performance-optimizer";

    public static string LatestReleaseApiUrl => $"https://api.github.com/repos/{Repository}/releases/latest";
    public static string LatestReleasePageUrl => $"https://github.com/{Repository}/releases/latest";

    /// <summary>逐段比较版本号（可带 v 前缀），latest 更高才返回 true。</summary>
    public static bool IsNewer(string? current, string? latest)
        => DriverUtils.CompareVersion(latest, current) > 0;

    /// <summary>解析 GitHub Releases API 响应；字段缺失时保持空字符串。</summary>
    public static ReleaseInfo? ParseRelease(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (root.TryGetProperty("message", out _) &&
                !root.TryGetProperty("tag_name", out _)) return null;

            return new ReleaseInfo
            {
                Tag = ReadString(root, "tag_name"),
                Name = ReadString(root, "name"),
                Url = ReadString(root, "html_url"),
                Notes = ReadString(root, "body"),
                PublishedAt = DateTimeOffset.TryParse(ReadString(root, "published_at"), out var at) ? at : null
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>查询最新发布版本。网络或接口错误通过异常上报，由界面决定如何提示。</summary>
    public static async Task<UpdateCheckResult> CheckAsync(
        HttpClient http, string currentVersion, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("GamePerfCenter", SanitizeVersion(currentVersion)));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"GitHub Releases 返回 {(int)response.StatusCode} {response.ReasonPhrase}");
        }

        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var release = ParseRelease(json)
            ?? throw new InvalidOperationException("GitHub Releases 返回了无法解析的内容");

        return new UpdateCheckResult
        {
            CurrentVersion = currentVersion,
            HasUpdate = IsNewer(currentVersion, release.Tag),
            Release = release
        };
    }

    private static string ReadString(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static string SanitizeVersion(string version)
        => string.IsNullOrWhiteSpace(version) ? "0.0" : version.Trim().TrimStart('v', 'V');
}