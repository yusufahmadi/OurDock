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
    private static readonly object CacheLock = new();

    [GeneratedRegex(@"^[\d\s\+\-\*\/\%\.\(\)]+$", RegexOptions.Compiled)]
    private static partial Regex SafeMathRegex();

    public static void WarmUpCache()
    {
        if (_cachedApps is not null) return;
        var t = new Thread(() =>
        {
            try { _ = GetInstalledApps(); }
            catch { /* Ignore warmup errors */ }
        })
        {
            IsBackground = true
        };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    public static void RefreshAppsCache()
    {
        lock (CacheLock)
        {
            _cachedApps = null;
        }
    }

    public static List<LauncherEntry> GetInstalledApps()
    {
        lock (CacheLock)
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

                        var (targetPath, args, _) = ShortcutResolver.Resolve(file);
                        if (!IsApplicationTarget(targetPath, args)) continue;
                        string iconPath = File.Exists(targetPath) ? targetPath : file;
                        map[name] = new LauncherEntry(name, "Application", file, IconHelper.GetIconForExecutable(iconPath));
                    }
                }
                catch
                {
                    // Skip inaccessible folders
                }
            }

            // Also include Store/UWP & modern Windows apps from shell:AppsFolder
            try
            {
                var shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType is not null)
                {
                    dynamic? shell = Activator.CreateInstance(shellType);
                    dynamic? folder = shell?.NameSpace("shell:AppsFolder");
                    if (folder is not null)
                    {
                        foreach (dynamic item in folder.Items())
                        {
                            try
                            {
                                string? name = item.Name as string;
                                string? appPath = item.Path as string;
                                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(appPath)) continue;
                                if (map.ContainsKey(name)) continue;
                                if (name.Contains("Uninstall", StringComparison.OrdinalIgnoreCase)) continue;
                                if (!IsApplicationTarget(appPath, string.Empty, allowShellAppId: true)) continue;

                                string parsingName = $"shell:AppsFolder\\{appPath}";
                                var icon = IconHelper.GetIconForShellApp(parsingName);
                                if (icon is null && File.Exists(appPath))
                                    icon = IconHelper.GetIconForExecutable(appPath);

                                map[name] = new LauncherEntry(name, "App", parsingName, icon);
                            }
                            catch
                            {
                                // Skip individual shell item errors
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore if Shell.Application enumeration is unavailable on this thread/host
            }

            _cachedApps = map.Values.OrderBy(x => x.Title, StringComparer.OrdinalIgnoreCase).ToList();
            return _cachedApps;
        }
    }

    private static bool IsApplicationTarget(string targetPath, string args, bool allowShellAppId = false)
    {
        if (targetPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            targetPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            args.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            args.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(targetPath))
            return true; // Advertised/MSI shortcut

        if (Directory.Exists(targetPath))
            return false;

        string ext = Path.GetExtension(targetPath);
        if (string.IsNullOrEmpty(ext))
            return allowShellAppId || !File.Exists(targetPath);

        return ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".msc", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase);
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
        Action restartDock,
        bool includeWebSearch = true,
        bool appsOnly = false)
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
                    GetIconForEntryPath(p.ExecutablePath, p.CustomIconPath)));
            }
            return results;
        }

        // 1. Instant calculator
        if (!appsOnly)
        {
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
        }

        // 2. Built-in OurDock / System commands
        if (!appsOnly)
        {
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
        }

        // 3. Installed Start Menu apps + Pinned apps
        var seen = new HashSet<string>(results.Select(r => r.Title), StringComparer.OrdinalIgnoreCase);

        foreach (var p in pinnedApps.Where(x => !x.IsSeparator && x.Name.Contains(q, StringComparison.OrdinalIgnoreCase)))
        {
            if (appsOnly && (p.ExecutablePath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                             p.ExecutablePath.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                continue;

            if (seen.Add(p.Name))
            {
                results.Add(new LauncherEntry(
                    p.Name,
                    "Pinned App",
                    p.ExecutablePath,
                    GetIconForEntryPath(p.ExecutablePath, p.CustomIconPath)));
            }
        }

        foreach (var app in GetInstalledApps())
        {
            if (appsOnly && (app.FilePath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                             app.FilePath.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                continue;

            if (app.Title.Contains(q, StringComparison.OrdinalIgnoreCase) && seen.Add(app.Title))
            {
                results.Add(app);
                if (results.Count >= (appsOnly ? 24 : 8)) break;
            }
        }

        // 4. Web search fallback
        if (includeWebSearch && !appsOnly && results.Count < 8)
        {
            string url = $"https://www.google.com/search?q={Uri.EscapeDataString(q)}";
            results.Add(new LauncherEntry($"Search web for \"{q}\"", "Open in default browser", url, null));
        }

        return results.Take(appsOnly ? 24 : 8).ToList();
    }

    public static ImageSource? GetIconForEntryPath(string? path, string? customIconPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customIconPath))
        {
            var custom = IconHelper.LoadCustomImage(customIconPath);
            if (custom is not null) return custom;
        }

        if (string.IsNullOrWhiteSpace(path))
            return null;

        if (path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            return IconHelper.GetIconForShellApp(path);

        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var (targetPath, _, _) = ShortcutResolver.Resolve(path);
            string iconPath = File.Exists(targetPath) ? targetPath : path;
            return IconHelper.GetIconForExecutable(iconPath);
        }

        return IconHelper.GetIconForExecutable(path);
    }

    public static void Execute(LauncherEntry entry, bool asAdmin = false)
    {
        if (entry.CustomAction is not null)
        {
            entry.CustomAction();
            return;
        }

        if (string.IsNullOrWhiteSpace(entry.FilePath)) return;
        try
        {
            if (entry.FilePath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = entry.FilePath,
                    UseShellExecute = true
                });
                return;
            }

            var psi = new ProcessStartInfo
            {
                FileName = entry.FilePath,
                UseShellExecute = true
            };
            if (asAdmin)
                psi.Verb = "runas";

            Process.Start(psi);
        }
        catch
        {
            // Ignore launch failures or UAC cancel
        }
    }

    public static void OpenFileLocation(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || filePath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            string target = filePath;
            if (filePath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var (resolved, _, _) = ShortcutResolver.Resolve(filePath);
                if (File.Exists(resolved))
                    target = resolved;
            }

            if (File.Exists(target))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{target}\"",
                    UseShellExecute = true
                });
            }
            else if (Directory.Exists(target))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{target}\"",
                    UseShellExecute = true
                });
            }
        }
        catch
        {
            // Ignore
        }
    }
}
