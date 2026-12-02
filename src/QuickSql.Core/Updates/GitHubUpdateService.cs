using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace QuickSql.Core.Updates;

public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string? DownloadUrl,
    string? ReleaseUrl);

/// <summary>
/// Lightweight GitHub Releases update checker for hitalo-lima/SQuickL.
/// </summary>
public sealed class GitHubUpdateService
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/hitalo-lima/SQuickL/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    public static string GetCurrentVersionString()
    {
        var ver = Assembly.GetEntryAssembly()?.GetName().Version;
        return ver is null ? "1.0.0" : $"{ver.Major}.{ver.Minor}.{ver.Build}";
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        string currentStr = GetCurrentVersionString();
        Version currentVer = ParseVersion(currentStr);

        using var response = await Http.GetAsync(LatestReleaseApiUrl, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        var root = doc.RootElement;

        string tagName = root.TryGetProperty("tag_name", out var tagProp)
            ? tagProp.GetString() ?? "0.0.0"
            : "0.0.0";
        string releaseUrl = root.TryGetProperty("html_url", out var urlProp)
            ? urlProp.GetString() ?? string.Empty
            : string.Empty;

        Version latestVer = ParseVersion(tagName);
        string? downloadUrl = null;

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                string name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                string url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? string.Empty : string.Empty;
                if (name.Equals("SQuickL-Setup.exe", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = url;
                    break;
                }
                if (string.IsNullOrEmpty(downloadUrl) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = url;
                }
            }
        }

        bool isNewer = latestVer > currentVer && !string.IsNullOrWhiteSpace(downloadUrl);
        return new UpdateCheckResult(
            isNewer,
            currentStr,
            tagName.TrimStart('v', 'V'),
            downloadUrl,
            releaseUrl);
    }

    public async Task DownloadAndLaunchInstallerAsync(string downloadUrl, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadUrl);

        string tempInstaller = Path.Combine(Path.GetTempPath(), "SQuickL-Setup-Update.exe");

        using var response = await Http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using (var remoteStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var fileStream = File.Create(tempInstaller))
        {
            await remoteStream.CopyToAsync(fileStream, ct).ConfigureAwait(false);
        }

        Process.Start(new ProcessStartInfo(tempInstaller)
        {
            UseShellExecute = true
        });
    }

    internal static Version ParseVersion(string raw)
    {
        string cleaned = raw.Trim().TrimStart('v', 'V');
        int dashIdx = cleaned.IndexOf('-');
        if (dashIdx >= 0) cleaned = cleaned[..dashIdx];

        return Version.TryParse(cleaned, out var v)
            ? new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build))
            : new Version(0, 0, 0);
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SQuickL", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
