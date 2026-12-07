using System.Text.RegularExpressions;

namespace OurDock.Services;

public static partial class BadgeHelper
{
    [GeneratedRegex(@"(?:^|\s)[\(\[](\d{1,3})[\)\]]", RegexOptions.Compiled)]
    private static partial Regex UnreadCountRegex();

    public static string ExtractBadgeText(IEnumerable<RunningWindowInfo> windows)
    {
        int totalUnread = 0;

        foreach (var win in windows)
        {
            if (string.IsNullOrWhiteSpace(win.Title)) continue;

            var match = UnreadCountRegex().Match(win.Title);
            if (match.Success && int.TryParse(match.Groups[1].Value, out int count) && count is > 0 and <= 999)
            {
                totalUnread += count;
            }
        }

        if (totalUnread <= 0)
            return string.Empty;

        return totalUnread > 99 ? "99+" : totalUnread.ToString();
    }
}
