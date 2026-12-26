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
    private const uint PROCESS_VM_OPERATION = 0x0008;
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint MEM_COMMIT = 0x1000;
    private const uint MEM_RESERVE = 0x2000;
    private const uint MEM_RELEASE = 0x8000;
    private const uint PAGE_READWRITE = 0x04;
    private const uint TB_BUTTONCOUNT = 0x0418;
    private const uint TB_GETBUTTON = 0x0417;
    private const uint TB_GETBUTTONTEXTW = 0x044B;
    private const byte TBSTYLE_SEP = 0x01;

    [StructLayout(LayoutKind.Sequential)]
    private struct TBBUTTON64
    {
        public int iBitmap;
        public int idCommand;
        public byte fsState;
        public byte fsStyle;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public byte[] bReserved;
        public IntPtr dwData;
        public IntPtr iString;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TRAYDATA
    {
        public IntPtr hWnd;
        public uint uID;
        public uint uCallbackMessage;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, IntPtr lpBuffer, UIntPtr nSize, out UIntPtr lpNumberOfBytesRead);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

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
            if (rootKey is null)
            {
                // Windows 10 does not have Control Panel\NotifyIconSettings; fall back to ToolbarWindow32
                return GetActiveTrayAppsWin10Fallback(activeProcesses, seenExes);
            }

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

    private static List<TrayIconEntry> GetActiveTrayAppsWin10Fallback(
        Dictionary<string, (int Pid, string Name)> activeProcesses,
        HashSet<string> seenExes)
    {
        var results = new List<TrayIconEntry>();
        try
        {
            string explorerExe = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "explorer.exe");

            IntPtr shellTray = Win32.FindWindow("Shell_TrayWnd", null);
            IntPtr trayNotify = shellTray != IntPtr.Zero ? Win32.FindWindowEx(shellTray, IntPtr.Zero, "TrayNotifyWnd", null) : IntPtr.Zero;
            IntPtr sysPager = trayNotify != IntPtr.Zero ? Win32.FindWindowEx(trayNotify, IntPtr.Zero, "SysPager", null) : IntPtr.Zero;
            IntPtr mainToolbar = sysPager != IntPtr.Zero ? Win32.FindWindowEx(sysPager, IntPtr.Zero, "ToolbarWindow32", null) : IntPtr.Zero;

            IntPtr overflowHost = Win32.FindWindow("NotifyIconOverflowWindow", null);
            IntPtr overflowToolbar = overflowHost != IntPtr.Zero ? Win32.FindWindowEx(overflowHost, IntPtr.Zero, "ToolbarWindow32", null) : IntPtr.Zero;

            foreach (IntPtr toolbar in new[] { mainToolbar, overflowToolbar })
            {
                if (toolbar != IntPtr.Zero)
                    ReadToolbarTrayButtons(toolbar, explorerExe, activeProcesses, seenExes, results);
            }

            LogService.Info("SystemTrayService", $"Win10 ToolbarWindow32 fallback returned {results.Count} tray apps.");
        }
        catch (Exception ex)
        {
            LogService.Error("SystemTrayService", "GetActiveTrayAppsWin10Fallback failed", ex);
        }

        return results
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void ReadToolbarTrayButtons(
        IntPtr toolbarHwnd,
        string explorerExe,
        Dictionary<string, (int Pid, string Name)> activeProcesses,
        HashSet<string> seenExes,
        List<TrayIconEntry> results)
    {
        _ = Win32.GetWindowThreadProcessId(toolbarHwnd, out uint explorerPid);
        if (explorerPid == 0) return;

        IntPtr hProc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ, false, (int)explorerPid);
        if (hProc == IntPtr.Zero) return;

        IntPtr remoteBuf = IntPtr.Zero;
        IntPtr localTBBuf = IntPtr.Zero;
        IntPtr localTrayBuf = IntPtr.Zero;
        IntPtr localTextBuf = IntPtr.Zero;

        try
        {
            remoteBuf = VirtualAllocEx(hProc, IntPtr.Zero, (UIntPtr)4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
            if (remoteBuf == IntPtr.Zero) return;

            int tbSize = Marshal.SizeOf<TBBUTTON64>();
            int traySize = Marshal.SizeOf<TRAYDATA>();
            localTBBuf = Marshal.AllocHGlobal(tbSize);
            localTrayBuf = Marshal.AllocHGlobal(traySize);
            localTextBuf = Marshal.AllocHGlobal(520);

            int count = (int)SendMessage(toolbarHwnd, TB_BUTTONCOUNT, IntPtr.Zero, IntPtr.Zero);
            for (int i = 0; i < count; i++)
            {
                if (SendMessage(toolbarHwnd, TB_GETBUTTON, (IntPtr)i, remoteBuf) == IntPtr.Zero)
                    continue;

                if (!ReadProcessMemory(hProc, remoteBuf, localTBBuf, (UIntPtr)tbSize, out _))
                    continue;

                var btn = Marshal.PtrToStructure<TBBUTTON64>(localTBBuf);
                if ((btn.fsStyle & TBSTYLE_SEP) != 0 || btn.dwData == IntPtr.Zero)
                    continue;

                if (!ReadProcessMemory(hProc, btn.dwData, localTrayBuf, (UIntPtr)traySize, out _))
                    continue;

                var tray = Marshal.PtrToStructure<TRAYDATA>(localTrayBuf);
                if (tray.hWnd == IntPtr.Zero) continue;

                _ = Win32.GetWindowThreadProcessId(tray.hWnd, out uint ownerPid);
                if (ownerPid == 0) continue;

                string? exePath = TryGetExePathByPid((int)ownerPid);
                if (string.IsNullOrWhiteSpace(exePath)) continue;
                if (string.Equals(exePath, explorerExe, StringComparison.OrdinalIgnoreCase)) continue;
                if (!seenExes.Add(exePath)) continue;

                string tooltip = string.Empty;
                IntPtr textLen = SendMessage(toolbarHwnd, TB_GETBUTTONTEXTW, (IntPtr)btn.idCommand, IntPtr.Add(remoteBuf, 256));
                if (textLen.ToInt64() > 0 && textLen.ToInt64() < 260 &&
                    ReadProcessMemory(hProc, IntPtr.Add(remoteBuf, 256), localTextBuf, (UIntPtr)((textLen.ToInt64() + 1) * 2), out _))
                {
                    tooltip = Marshal.PtrToStringUni(localTextBuf) ?? string.Empty;
                }

                string displayName = CleanDisplayName(tooltip, exePath);
                string procName = activeProcesses.TryGetValue(exePath, out var procInfo)
                    ? procInfo.Name
                    : Path.GetFileNameWithoutExtension(exePath);

                ImageSource? icon = IconHelper.GetIconForExecutable(exePath, tray.hWnd) ?? GetExeIcon(exePath);
                results.Add(new TrayIconEntry(displayName, exePath, (int)ownerPid, procName, icon));
            }
        }
        finally
        {
            if (localTBBuf != IntPtr.Zero) Marshal.FreeHGlobal(localTBBuf);
            if (localTrayBuf != IntPtr.Zero) Marshal.FreeHGlobal(localTrayBuf);
            if (localTextBuf != IntPtr.Zero) Marshal.FreeHGlobal(localTextBuf);
            if (remoteBuf != IntPtr.Zero) VirtualFreeEx(hProc, remoteBuf, UIntPtr.Zero, MEM_RELEASE);
            CloseHandle(hProc);
        }
    }

    private static string? TryGetExePathByPid(int pid)
    {
        IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(hProc, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally
        {
            CloseHandle(hProc);
        }
    }
}
