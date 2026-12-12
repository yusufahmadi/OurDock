using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace OurDock.Services;

public sealed record AppNotificationEntry(
    uint Id,
    string AppName,
    string Title,
    string Body,
    DateTimeOffset CreationTime,
    string RelativeTime);

public static class NotificationCenterService
{
    public static async Task<(bool AccessAllowed, List<AppNotificationEntry> Items)> GetNotificationsAsync()
    {
        var items = new List<AppNotificationEntry>();
        try
        {
            var listener = UserNotificationListener.Current;
            var access = listener.GetAccessStatus();
            if (access == UserNotificationListenerAccessStatus.Unspecified)
            {
                access = await listener.RequestAccessAsync();
            }

            if (access != UserNotificationListenerAccessStatus.Allowed)
                return (false, items);

            var rawList = await listener.GetNotificationsAsync(NotificationKinds.Toast);
            foreach (var n in rawList.OrderByDescending(x => x.CreationTime))
            {
                try
                {
                    string appName = n.AppInfo?.DisplayInfo?.DisplayName ?? "App";
                    var textElements = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements();
                    var texts = textElements?.Select(t => t.Text?.Trim() ?? string.Empty)
                        .Where(t => !string.IsNullOrEmpty(t))
                        .ToList() ?? [];

                    string title = texts.Count > 0 ? texts[0] : appName;
                    string body = texts.Count > 1 ? string.Join(" — ", texts.Skip(1)) : string.Empty;

                    items.Add(new AppNotificationEntry(
                        n.Id,
                        appName,
                        title,
                        body,
                        n.CreationTime,
                        FormatRelativeTime(n.CreationTime)));
                }
                catch
                {
                    // Skip malformed notification
                }
            }

            return (true, items);
        }
        catch (Exception ex)
        {
            LogService.Warn("NotificationCenterService", "Failed to read notifications", ex);
            return (false, items);
        }
    }

    public static void ClearAll()
    {
        try
        {
            var listener = UserNotificationListener.Current;
            if (listener.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed)
                listener.ClearNotifications();
        }
        catch { }
    }

    private static string FormatRelativeTime(DateTimeOffset time)
    {
        var diff = DateTimeOffset.Now - time;
        if (diff.TotalSeconds < 60) return "Just now";
        if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes} min ago";
        if (diff.TotalHours < 24) return $"{(int)diff.TotalHours} h ago";
        return $"{(int)diff.TotalDays} d ago";
    }
}
