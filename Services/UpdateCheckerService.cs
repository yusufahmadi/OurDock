using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace OurDock.Services;

public sealed record UpdateCheckResult(
    bool Success,
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseUrl,
    string Message,
    string DownloadUrl = "",
    string AssetName = "",
    long AssetSizeBytes = 0,
    string ReleaseNotes = "");

public static class UpdateCheckerService
{
    private const string RepoOwner = "yusufahmadi";
    private const string RepoName = "OurDock";
    private static readonly HttpClient Http = CreateHttpClient(TimeSpan.FromSeconds(10));
    private static readonly HttpClient DownloadHttp = CreateHttpClient(TimeSpan.FromMinutes(5));

    public static string CurrentVersion
    {
        get
        {
            var ver = Assembly.GetExecutingAssembly().GetName().Version;
            return ver is null ? "1.6.0" : $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
        }
    }

    public static string RepoUrl => $"https://github.com/{RepoOwner}/{RepoName}";

    private static HttpClient CreateHttpClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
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
            string notes = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? string.Empty) : string.Empty;
            string latestClean = tag.Trim().TrimStart('v', 'V');

            string downloadUrl = string.Empty;
            string assetName = string.Empty;
            long assetSize = 0;

            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                JsonElement? exeAsset = null;
                JsonElement? zipAsset = null;

                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? string.Empty) : string.Empty;
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        exeAsset ??= asset;
                    }
                    else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        zipAsset ??= asset;
                    }
                }

                JsonElement? chosen = exeAsset ?? zipAsset;
                if (chosen is not null)
                {
                    assetName = chosen.Value.TryGetProperty("name", out var cn) ? (cn.GetString() ?? string.Empty) : string.Empty;
                    downloadUrl = chosen.Value.TryGetProperty("browser_download_url", out var du) ? (du.GetString() ?? string.Empty) : string.Empty;
                    assetSize = chosen.Value.TryGetProperty("size", out var sz) ? sz.GetInt64() : 0;
                }
            }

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
                    newer ? $"Update available: v{latestClean}" : $"You are up to date (v{current}).",
                    downloadUrl,
                    assetName,
                    assetSize,
                    notes);
            }

            return new UpdateCheckResult(
                true,
                false,
                current,
                string.IsNullOrEmpty(latestClean) ? current : latestClean,
                htmlUrl,
                $"Latest release: {tag}",
                downloadUrl,
                assetName,
                assetSize,
                notes);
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

    public static async Task<(bool Ok, string StagedExePath, string Error)> DownloadUpdateAsync(
        UpdateCheckResult update,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.DownloadUrl))
            return (false, string.Empty, "No downloadable .exe or .zip asset found in this GitHub Release.");

        try
        {
            string updatesDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OurDock",
                "updates");
            Directory.CreateDirectory(updatesDir);

            // Clean old staged files
            foreach (string oldFile in Directory.GetFiles(updatesDir))
            {
                try { File.Delete(oldFile); } catch { }
            }

            string rawFileName = string.IsNullOrWhiteSpace(update.AssetName) ? "OurDock.exe" : Path.GetFileName(update.AssetName);
            string downloadPath = Path.Combine(updatesDir, rawFileName);

            using var resp = await DownloadHttp.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            long totalBytes = resp.Content.Headers.ContentLength ?? update.AssetSizeBytes;
            await using (var sourceStream = await resp.Content.ReadAsStreamAsync(ct))
            await using (var fileStream = new FileStream(downloadPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                byte[] buffer = new byte[81920];
                long readTotal = 0;
                int read;
                while ((read = await sourceStream.ReadAsync(buffer, ct)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
                    readTotal += read;
                    if (totalBytes > 0)
                        progress?.Report(Math.Clamp(readTotal * 100.0 / totalBytes, 0, 100));
                }
            }

            progress?.Report(100);

            string finalExePath = downloadPath;
            if (downloadPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                finalExePath = Path.Combine(updatesDir, $"OurDock-v{update.LatestVersion}.exe");
                using var archive = ZipFile.OpenRead(downloadPath);
                var exeEntry = archive.Entries.FirstOrDefault(e =>
                    e.Name.Equals("OurDock.exe", StringComparison.OrdinalIgnoreCase))
                    ?? archive.Entries.FirstOrDefault(e =>
                    e.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));

                if (exeEntry is null)
                    return (false, string.Empty, "Downloaded .zip does not contain OurDock.exe.");

                exeEntry.ExtractToFile(finalExePath, overwrite: true);
                try { File.Delete(downloadPath); } catch { }
            }

            if (!IsValidWindowsExecutable(finalExePath))
                return (false, string.Empty, "Downloaded file is corrupted or not a valid Windows executable.");

            return (true, finalExePath, string.Empty);
        }
        catch (OperationCanceledException)
        {
            return (false, string.Empty, "Update download was cancelled.");
        }
        catch (Exception ex)
        {
            LogService.Error("UpdateChecker", "DownloadUpdateAsync failed", ex);
            return (false, string.Empty, ex.Message);
        }
    }

    public static bool ApplyUpdateAndRestart(string stagedExePath, out string error)
    {
        error = string.Empty;
        try
        {
            if (string.IsNullOrWhiteSpace(stagedExePath) || !File.Exists(stagedExePath))
            {
                error = "Staged update file not found.";
                return false;
            }

            string? targetExePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(targetExePath) || !targetExePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                error = "Cannot determine current executable path.";
                return false;
            }

            string targetDir = Path.GetDirectoryName(targetExePath) ?? AppContext.BaseDirectory;
            bool needsElevation = !IsDirectoryWritable(targetDir);

            string scriptPath = Path.Combine(Path.GetTempPath(), $"ourdock-update-{Guid.NewGuid():N}.ps1");
            int currentPid = Environment.ProcessId;

            string escapedSource = stagedExePath.Replace("'", "''");
            string escapedTarget = targetExePath.Replace("'", "''");
            string escapedDir = targetDir.Replace("'", "''");
            string escapedSelf = scriptPath.Replace("'", "''");

            var script = new StringBuilder();
            script.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
            script.AppendLine($"$oldPid = {currentPid}");
            script.AppendLine($"$source = '{escapedSource}'");
            script.AppendLine($"$target = '{escapedTarget}'");
            script.AppendLine($"$workDir = '{escapedDir}'");
            script.AppendLine($"$self = '{escapedSelf}'");
            script.AppendLine("for ($i = 0; $i -lt 40; $i++) {");
            script.AppendLine("    if (-not (Get-Process -Id $oldPid -ErrorAction SilentlyContinue)) { break }");
            script.AppendLine("    Start-Sleep -Milliseconds 250");
            script.AppendLine("}");
            script.AppendLine("$replaced = $false");
            script.AppendLine("for ($i = 0; $i -lt 15; $i++) {");
            script.AppendLine("    try {");
            script.AppendLine("        Copy-Item -LiteralPath $source -Destination $target -Force -ErrorAction Stop");
            script.AppendLine("        $replaced = $true");
            script.AppendLine("        break");
            script.AppendLine("    } catch {");
            script.AppendLine("        Start-Sleep -Milliseconds 300");
            script.AppendLine("    }");
            script.AppendLine("}");
            script.AppendLine("if ($replaced) {");
            script.AppendLine("    Remove-Item -LiteralPath $source -Force -ErrorAction SilentlyContinue");
            script.AppendLine("}");
            script.AppendLine("Start-Process -FilePath $target -WorkingDirectory $workDir");
            script.AppendLine("Remove-Item -LiteralPath $self -Force -ErrorAction SilentlyContinue");

            File.WriteAllText(scriptPath, script.ToString(), Encoding.UTF8);

            App.ReleaseSingleInstanceMutexStatic();

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            if (needsElevation)
                psi.Verb = "runas";

            Process.Start(psi);

            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                System.Windows.Application.Current.Shutdown();
            });
            return true;
        }
        catch (Exception ex)
        {
            LogService.Error("UpdateChecker", "ApplyUpdateAndRestart failed", ex);
            error = ex.Message;
            return false;
        }
    }

    private static bool IsValidWindowsExecutable(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length < 100_000)
                return false;

            Span<byte> header = stackalloc byte[2];
            using var fs = File.OpenRead(path);
            return fs.Read(header) == 2 && header[0] == 0x4D && header[1] == 0x5A;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsDirectoryWritable(string dirPath)
    {
        try
        {
            string probe = Path.Combine(dirPath, $".ourdock-write-test-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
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
