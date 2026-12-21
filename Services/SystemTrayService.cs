using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using OurDock.Native;

namespace OurDock.Services;

public sealed record TrayIconEntry(
    string Name,
    string ExePath,
    int ProcessId,
    string ProcessName,
    ImageSource? Icon);

public static class SystemTrayService
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(
        [MarshalAs(UnmanagedType.LPStruct)] Guid rfid,
        uint dwFlags,
        IntPtr hToken,
        out IntPtr ppszPath);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(
        IntPtr hProcess,
        uint dwFlags,
        StringBuilder lpExeName,
        ref int lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    public static List<TrayIconEntry> GetActiveTrayApps()
    {
        var results = new List<TrayIconEntry>();
        var activeProcesses = GetRunningProcessMap();
        var seenExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var rootKey = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
            if (rootKey is null) return results;

            string explorerExe = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "explorer.exe");

            foreach (string subName in rootKey.GetSubKeyNames())
            {
                try
                {
                    using var sub = rootKey.OpenSubKey(subName);
                    if (sub is null) continue;

                    if (sub.GetValue("ExecutablePath") is not string rawExe || string.IsNullOrWhiteSpace(rawExe))
                        continue;

                    string resolvedExe = ResolveKnownFolderPath(Environment.ExpandEnvironmentVariables(rawExe.Trim()));
                    if (string.IsNullOrWhiteSpace(resolvedExe)) continue;
                    if (string.Equals(resolvedExe, explorerExe, StringComparison.OrdinalIgnoreCase)) continue;

                    if (!activeProcesses.TryGetValue(resolvedExe, out var procInfo))
                        continue;

                    if (!seenExes.Add(resolvedExe))
                        continue;

                    string rawTooltip = sub.GetValue("InitialTooltip") as string ?? string.Empty;
                    string displayName = CleanDisplayName(rawTooltip, resolvedExe);

                    ImageSource? icon = null;
                    if (IconHelper.HasEmbeddedIcon(resolvedExe))
                        icon = IconHelper.GetIconForExecutable(resolvedExe);

                    if (icon is null && sub.GetValue("IconSnapshot") is byte[] pngBytes && pngBytes.Length > 0)
                        icon = DecodePngIcon(pngBytes);

                    icon ??= IconHelper.GetIconForExecutable(resolvedExe);
                    icon ??= GetExeIcon(resolvedExe);

                    results.Add(new TrayIconEntry(
                        displayName,
                        resolvedExe,
                        procInfo.Pid,
                        procInfo.Name,
                        icon));
                }
                catch
                {
                    // Skip unreadable registry entries
                }
            }
        }
        catch (Exception ex)
        {
            LogService.Error("SystemTrayService", "GetActiveTrayApps failed", ex);
        }

        return results
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static bool TryOpenApp(TrayIconEntry entry)
    {
        try
        {
            if (entry.ExePath.Contains("securityhealthsystray", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo("windowsdefender:") { UseShellExecute = true });
                return true;
            }

            if (entry.ProcessId > 0)
            {
                try
                {
                    using var proc = Process.GetProcessById(entry.ProcessId);
                    if (proc.MainWindowHandle != IntPtr.Zero)
                    {
                        Win32.ShowWindow(proc.MainWindowHandle, Win32.SW_RESTORE);
                        Win32.SetForegroundWindow(proc.MainWindowHandle);
                        return true;
                    }
                }
                catch
                {
                    // Fall through to relaunch
                }
            }

            if (File.Exists(entry.ExePath))
            {
                Process.Start(new ProcessStartInfo(entry.ExePath) { UseShellExecute = true });
                return true;
            }
        }
        catch
        {
            // Fallback handled by caller
        }
        return false;
    }

    public static bool TryEndProcess(int processId)
    {
        if (processId <= 0) return false;
        try
        {
            using var proc = Process.GetProcessById(processId);
            if (string.Equals(proc.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase))
                return false;
            proc.Kill(entireProcessTree: true);
            return true;
        }
        catch (Exception ex)
        {
            LogService.Error("SystemTrayService", $"TryEndProcess({processId}) failed", ex);
            return false;
        }
    }

    private static Dictionary<string, (int Pid, string Name)> GetRunningProcessMap()
    {
        var map = new Dictionary<string, (int Pid, string Name)>(StringComparer.OrdinalIgnoreCase);
        var sb = new StringBuilder(1024);

        foreach (var p in Process.GetProcesses())
        {
            try
            {
                IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                if (hProc == IntPtr.Zero) continue;
                try
                {
                    sb.Clear();
                    int size = sb.Capacity;
                    if (QueryFullProcessImageName(hProc, 0, sb, ref size) && size > 0)
                    {
                        string path = sb.ToString();
                        map.TryAdd(path, (p.Id, p.ProcessName));
                    }
                }
                finally
                {
                    CloseHandle(hProc);
                }
            }
            catch
            {
                // Skip protected processes
            }
            finally
            {
                p.Dispose();
            }
        }

        return map;
    }

    private static string ResolveKnownFolderPath(string path)
    {
        if (path.Length >= 38 && path[0] == '{' && path[37] == '}')
        {
            if (Guid.TryParse(path[..38], out var kfGuid))
            {
                if (SHGetKnownFolderPath(kfGuid, 0, IntPtr.Zero, out IntPtr ptr) == 0 && ptr != IntPtr.Zero)
                {
                    try
                    {
                        string? folder = Marshal.PtrToStringUni(ptr);
                        if (!string.IsNullOrEmpty(folder))
                        {
                            string rest = path.Length > 38 ? path[38..].TrimStart('\\', '/') : string.Empty;
                            return string.IsNullOrEmpty(rest) ? folder : Path.Combine(folder, rest);
                        }
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(ptr);
                    }
                }
            }
        }
        return path;
    }

    private static string CleanDisplayName(string tooltip, string exePath)
    {
        if (!string.IsNullOrWhiteSpace(tooltip))
        {
            string firstLine = tooltip
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault()?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(firstLine))
                return firstLine;
        }
        return Path.GetFileNameWithoutExtension(exePath);
    }

    private static ImageSource? DecodePngIcon(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? GetExeIcon(string exePath)
    {
        if (!File.Exists(exePath)) return null;
        try
        {
            using Icon? ico = Icon.ExtractAssociatedIcon(exePath);
            if (ico is null) return null;
            var bmp = Imaging.CreateBitmapSourceFromHIcon(
                ico.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
