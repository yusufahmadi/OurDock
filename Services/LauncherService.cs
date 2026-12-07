using System.Data;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using OurDock.Models;

namespace OurDock.Services;

public sealed record LauncherEntry(
    string Title,
    string Subtitle,
    string FilePath,
    ImageSource? Icon,
    Action? CustomAction = null);

public static partial class LauncherService
{
    private static List<LauncherEntry>? _cachedApps;

    [GeneratedRegex(@"^[\d\s\+\-\*\/\%\.\(\)]+$", RegexOptions.Compiled)]
    private static partial Regex SafeMathRegex();

    public static void WarmUpCache()
    {
        if (_cachedApps is null)
            _ = GetInstalledApps();
    }

    public static List<LauncherEntry> GetInstalledApps()
    {
        if (_cachedApps is not null)
            return _cachedApps;

        var map = new Dictionary<string, LauncherEntry>(StringComparer.OrdinalIgnoreCase);

        string[] roots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
        ];

        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (string.IsNullOrWhiteSpace(name) || map.ContainsKey(name)) continue;
                    if (name.Contains("Uninstall", StringComparison.OrdinalIgnoreCase)) continue;

                    var (targetPath, _, _) = ShortcutResolver.Resolve(file);
                    string iconPath = File.Exists(targetPath) ? targetPath : file;
                    map[name] = new LauncherEntry(name, "Application", file, IconHelper.GetIconForExecutable(iconPath));
                }
            }
            catch
            {
                // Skip inaccessible folders
            }
        }

        _cachedApps = map.Values.OrderBy(x => x.Title).ToList();
        return _cachedApps;
    }

    public static string? TryEvaluateMath(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;
        string expr = query.Trim();
        if (expr.StartsWith('='))
            expr = expr[1..].Trim();

        if (expr.Length < 3 || !SafeMathRegex().IsMatch(expr)) return null;
        if (!expr.Any(c => c is '+' or '-' or '*' or '/' or '%')) return null;

        try
        {
            using var dt = new DataTable();
            var result = dt.Compute(expr, string.Empty);
            if (result is null || result == DBNull.Value) return null;
            return Convert.ToString(result, System.Globalization.CultureInfo.InvariantCulture);
        }
        catch
        {
            return null;
        }
    }

    public static List<LauncherEntry> Search(
        string query,
        IReadOnlyList<PinnedAppConfig> pinnedApps,
        Action openPreferences,
        Action restartDock)
    {
        var results = new List<LauncherEntry>();
        string q = query.Trim();

        if (string.IsNullOrEmpty(q))
        {
            foreach (var p in pinnedApps.Where(x => !x.IsSeparator).Take(6))
            {
                results.Add(new LauncherEntry(
                    p.Name,
                    "Pinned App",
                    p.ExecutablePath,
                    IconHelper.LoadCustomImage(p.CustomIconPath) ?? IconHelper.GetIconForExecutable(p.ExecutablePath)));
            }
            return results;
        }

        // 1. Instant calculator
        var math = TryEvaluateMath(q);
        if (!string.IsNullOrWhiteSpace(math))
        {
            results.Add(new LauncherEntry(
                $"= {math}",
                "Calculator — Press Enter to copy",
                string.Empty,
                null,
                () => System.Windows.Clipboard.SetText(math)));
        }

        // 2. Built-in OurDock / System commands
        LauncherEntry[] builtIns =
        [
            new("OurDock Preferences", "OurDock Settings", string.Empty, null, openPreferences),
            new("Restart OurDock", "Reload Dock & Top Bar", string.Empty, null, restartDock),
            new("Recycle Bin", "System Folder", string.Empty, RecycleBinService.GetIcon(true), RecycleBinService.Open),
            new("Windows Settings", "System Settings", "ms-settings:", null)
        ];

        foreach (var b in builtIns)
        {
            if (b.Title.Contains(q, StringComparison.OrdinalIgnoreCase))
                results.Add(b);
        }

        // 3. Installed Start Menu apps + Pinned apps
        var seen = new HashSet<string>(results.Select(r => r.Title), StringComparer.OrdinalIgnoreCase);

        foreach (var p in pinnedApps.Where(x => !x.IsSeparator && x.Name.Contains(q, StringComparison.OrdinalIgnoreCase)))
        {
            if (seen.Add(p.Name))
            {
                results.Add(new LauncherEntry(
                    p.Name,
                    "Pinned App",
                    p.ExecutablePath,
                    IconHelper.LoadCustomImage(p.CustomIconPath) ?? IconHelper.GetIconForExecutable(p.ExecutablePath)));
            }
        }

        foreach (var app in GetInstalledApps())
        {
            if (app.Title.Contains(q, StringComparison.OrdinalIgnoreCase) && seen.Add(app.Title))
            {
                results.Add(app);
                if (results.Count >= 8) break;
            }
        }

        // 4. Web search fallback
        if (results.Count < 8)
        {
            string url = $"https://www.google.com/search?q={Uri.EscapeDataString(q)}";
            results.Add(new LauncherEntry($"Search web for \"{q}\"", "Open in default browser", url, null));
        }

        return results.Take(8).ToList();
    }

    public static void Execute(LauncherEntry entry)
    {
        if (entry.CustomAction is not null)
        {
            entry.CustomAction();
            return;
        }

        if (string.IsNullOrWhiteSpace(entry.FilePath)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = entry.FilePath,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore launch failures
        }
    }
}
