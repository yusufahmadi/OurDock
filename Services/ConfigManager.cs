using System.IO;
using System.Text.Json;
using OurDock.Models;

namespace OurDock.Services;

public static class ConfigManager
{
    private static readonly string ConfigDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OurDock");

    private static readonly string ConfigPath = Path.Combine(ConfigDirectory, "config.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static DockConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var loaded = JsonSerializer.Deserialize<DockConfig>(json, JsonOptions);
                if (loaded is not null)
                    return loaded;
            }
        }
        catch
        {
            // Fallback to default config if file is corrupted
        }

        var defaults = CreateDefaultConfig();
        Save(defaults);
        return defaults;
    }

    public static void Save(DockConfig config)
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectory);
            var json = JsonSerializer.Serialize(config, JsonOptions);
            File.WriteAllText(ConfigPath, json);
        }
        catch
        {
            // Ignore write errors in restricted environments
        }
    }

    private static DockConfig CreateDefaultConfig()
    {
        var taskbarPinned = TaskbarService.GetTaskbarPinnedApps();
        if (taskbarPinned.Count > 0)
        {
            return new DockConfig { PinnedApps = taskbarPinned };
        }

        var windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);

        var candidates = new List<PinnedAppConfig>
        {
            new() { Name = "File Explorer", ExecutablePath = Path.Combine(windir, "explorer.exe") },
            new() { Name = "Notepad", ExecutablePath = Path.Combine(system32, "notepad.exe") },
            new() { Name = "Windows Terminal", ExecutablePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe") },
            new() { Name = "Microsoft Edge", ExecutablePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe") },
            new() { Name = "Task Manager", ExecutablePath = Path.Combine(system32, "Taskmgr.exe") }
        };

        return new DockConfig
        {
            AutoHideMode = AutoHideMode.FullscreenOnly,
            IconSize = 46,
            DockOpacity = 0.85,
            BottomOffset = 6,
            PinnedApps = candidates.Where(c => File.Exists(c.ExecutablePath)).ToList()
        };
    }
}
