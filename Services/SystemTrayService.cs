using System.Windows.Automation;
using OurDock.Native;

namespace OurDock.Services;

public sealed record TrayIconEntry(
    string Name,
    AutomationElement Element,
    System.Windows.Rect Bounds);

public static class SystemTrayService
{
    private static readonly HashSet<string> IgnoredAutomationIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "StartButton",
        "SearchButton",
        "TaskViewButton",
        "WidgetsButton",
        "ChatButton",
        "ShowDesktopButton",
        "SystemTrayIcon"
    };

    public static List<TrayIconEntry> GetTrayItemsViaUia()
    {
        var results = new List<TrayIconEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var trayHwnd = Win32.FindWindow("Shell_TrayWnd", null);
            if (trayHwnd == IntPtr.Zero) return results;

            var trayRoot = AutomationElement.FromHandle(trayHwnd);
            if (trayRoot is null) return results;

            // Find the notification / system tray region inside Shell_TrayWnd
            var trayButtons = trayRoot.FindAll(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));

            foreach (AutomationElement btn in trayButtons)
            {
                try
                {
                    string name = btn.Current.Name?.Trim() ?? string.Empty;
                    string autoId = btn.Current.AutomationId ?? string.Empty;
                    string className = btn.Current.ClassName ?? string.Empty;

                    if (string.IsNullOrWhiteSpace(name)) continue;
                    if (IgnoredAutomationIds.Contains(autoId)) continue;
                    if (autoId.StartsWith("Appid:", StringComparison.OrdinalIgnoreCase)) continue;
                    if (className.Contains("Taskbar", StringComparison.OrdinalIgnoreCase) &&
                        !className.Contains("SystemTray", StringComparison.OrdinalIgnoreCase) &&
                        !autoId.Contains("Notify", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    // Filter to notification/system tray elements (or chevron overflow)
                    bool looksLikeTray =
                        className.Contains("SystemTray", StringComparison.OrdinalIgnoreCase) ||
                        className.Contains("NotifyIcon", StringComparison.OrdinalIgnoreCase) ||
                        autoId.Contains("Notify", StringComparison.OrdinalIgnoreCase) ||
                        autoId.Contains("SystemTray", StringComparison.OrdinalIgnoreCase) ||
                        autoId.Contains("Overflow", StringComparison.OrdinalIgnoreCase);

                    if (!looksLikeTray) continue;
                    if (!seen.Add(name)) continue;

                    var rect = btn.Current.BoundingRectangle;
                    results.Add(new TrayIconEntry(
                        name,
                        btn,
                        new System.Windows.Rect(rect.X, rect.Y, rect.Width, rect.Height)));
                }
                catch
                {
                    // Skip transient UIA elements
                }
            }
        }
        catch
        {
            // UIA unavailable or tray structure changed
        }

        return results;
    }

    public static bool TryInvoke(TrayIconEntry entry)
    {
        try
        {
            if (entry.Element.TryGetCurrentPattern(InvokePattern.Pattern, out var patternObj) &&
                patternObj is InvokePattern invoke)
            {
                invoke.Invoke();
                return true;
            }
        }
        catch
        {
            // Fallback handled by caller
        }
        return false;
    }
}
