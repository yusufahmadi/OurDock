using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace OurDock.Services;

public sealed record UpdateCheckResult(
    bool Success,
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseUrl,
    string Message);

public static class UpdateCheckerService
{
    private const string RepoOwner = "yusufahmadi";
    private const string RepoName = "OurDock";
    private static readonly HttpClient Http = CreateHttpClient();

    public static string CurrentVersion
    {
        get
        {
            var ver = Assembly.GetExecutingAssembly().GetName().Version;
            return ver is null ? "1.1.0" : $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
        }
    }

    public static string RepoUrl => $"https://github.com/{RepoOwner}/{RepoName}";

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"OurDock/{CurrentVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync()
    {
        string current = CurrentVersion;
        try
        {
            string url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    false,
                    false,
                    current,
                    current,
                    $"{RepoUrl}/releases",
                    $"GitHub returned {(int)resp.StatusCode} ({resp.ReasonPhrase}).");
            }

            string json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? string.Empty) : string.Empty;
            string htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? (urlEl.GetString() ?? $"{RepoUrl}/releases") : $"{RepoUrl}/releases";
            string latestClean = tag.Trim().TrimStart('v', 'V');

            if (Version.TryParse(latestClean, out var latestVer) &&
                Version.TryParse(current, out var currentVer))
            {
                bool newer = latestVer > currentVer;
                return new UpdateCheckResult(
                    true,
                    newer,
                    current,
                    latestClean,
                    htmlUrl,
                    newer ? $"Update available: v{latestClean}" : $"You are up to date (v{current}).");
            }

            return new UpdateCheckResult(
                true,
                false,
                current,
                string.IsNullOrEmpty(latestClean) ? current : latestClean,
                htmlUrl,
                $"Latest release: {tag}");
        }
        catch (Exception ex)
        {
            LogService.Warn("UpdateChecker", "CheckForUpdatesAsync failed", ex);
            return new UpdateCheckResult(
                false,
                false,
                current,
                current,
                $"{RepoUrl}/releases",
                $"Unable to check updates: {ex.Message}");
        }
    }

    public static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell errors
        }
    }
}
