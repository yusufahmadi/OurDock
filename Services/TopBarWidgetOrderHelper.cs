namespace OurDock.Services;

public static class TopBarWidgetOrderHelper
{
    public static readonly IReadOnlyList<string> DefaultOrder =
    [
        "SystemStats",
        "Spotlight",
        "Media",
        "SystemTray",
        "Timer",
        "Wifi",
        "Battery",
        "Clock",
        "ControlCenter",
        "Wallpaper",
        "Notifications",
        "WindowManager",
        "Profile"
    ];

    public static List<string> Normalize(IEnumerable<string>? configured)
    {
        var result = new List<string>(DefaultOrder.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (configured is not null)
        {
            foreach (var item in configured)
            {
                if (string.IsNullOrWhiteSpace(item)) continue;
                var canonical = DefaultOrder.FirstOrDefault(
                    k => string.Equals(k, item.Trim(), StringComparison.OrdinalIgnoreCase));
                if (canonical is not null && seen.Add(canonical))
                    result.Add(canonical);
            }
        }

        foreach (var def in DefaultOrder)
        {
            if (seen.Add(def))
                result.Add(def);
        }

        return result;
    }
}
