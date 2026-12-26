using System.Diagnostics;
using System.IO;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace OurDock.Services;

public sealed record AppNotificationEntry(
    uint Id,
    string AppName,
    string Title,
    string Body,
    DateTimeOffset CreationTime,
    string RelativeTime,
    string AppUserModelId = "",
    bool IsAlarm = false);

public static class NotificationCenterService
{
    private static readonly HashSet<uint> SeenIds = [];
    private static readonly HashSet<uint> DismissedIds = [];
    private static bool _listening;
    private static int _pollingStarted;
    private static int _cachedCount;

    public static event Action<AppNotificationEntry>? NewNotificationArrived;
    public static event Action<uint>? NotificationRemoved;
    public static event Action<int>? NotificationCountChanged;

    public static void ScheduleAlarmSnooze(AppNotificationEntry entry, int minutes)
    {
        int mins = Math.Clamp(minutes, 1, 180);
        var fireAt = DateTimeOffset.Now.AddMinutes(mins);
        LogService.Info("NotificationCenterService", $"Snoozed alarm '{entry.Title}' for {mins} min (until {fireAt:HH:mm:ss})");

        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromMinutes(mins));
            var snoozedEntry = entry with
            {
                Id = (uint)Random.Shared.Next(1_000_000, int.MaxValue),
                CreationTime = DateTimeOffset.Now,
                RelativeTime = "Just now",
                Body = string.IsNullOrWhiteSpace(entry.Body)
                    ? $"Snoozed ({mins} min)"
                    : $"{entry.Body} • Snoozed ({mins} min)",
                IsAlarm = true
            };
            NewNotificationArrived?.Invoke(snoozedEntry);
        });
    }

    public static int CachedCount => Volatile.Read(ref _cachedCount);

    public static async Task StartListeningAsync()
    {
        if (_listening) return;
        try
        {
            var listener = UserNotificationListener.Current;
            var access = listener.GetAccessStatus();
            if (access == UserNotificationListenerAccessStatus.Unspecified)
                access = await listener.RequestAccessAsync();

            if (access != UserNotificationListenerAccessStatus.Allowed)
                return;

            _listening = true;
            var existing = await listener.GetNotificationsAsync(NotificationKinds.Toast);
            lock (SeenIds)
            {
                SeenIds.Clear();
                foreach (var n in existing)
                    SeenIds.Add(n.Id);
            }
            Volatile.Write(ref _cachedCount, existing.Count);
            NotificationCountChanged?.Invoke(existing.Count);

            try
            {
                listener.NotificationChanged += OnListenerNotificationChanged;
            }
            catch (Exception subEx)
            {
                LogService.Info("NotificationCenterService", $"NotificationChanged unavailable ({subEx.GetType().Name}); using polling fallback.");
                StartPollingFallback(listener);
            }
        }
        catch (Exception ex)
        {
            LogService.Warn("NotificationCenterService", "StartListeningAsync failed", ex);
        }
    }

    private static void StartPollingFallback(UserNotificationListener listener)
    {
        if (Interlocked.Exchange(ref _pollingStarted, 1) != 0)
            return;

        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    await Task.Delay(1500);
                    var rawList = await listener.GetNotificationsAsync(NotificationKinds.Toast);

                    HashSet<uint> dismissedSnapshot;
                    lock (DismissedIds)
                        dismissedSnapshot = [.. DismissedIds];

                    var currentIds = new HashSet<uint>();
                    var addedNotifications = new List<UserNotification>();

                    foreach (var n in rawList)
                    {
                        if (dismissedSnapshot.Contains(n.Id))
                            continue;

                        currentIds.Add(n.Id);
                    }

                    List<uint> removedIds = [];
                    lock (SeenIds)
                    {
                        foreach (var n in rawList)
                        {
                            if (!currentIds.Contains(n.Id))
                                continue;

                            if (SeenIds.Add(n.Id))
                                addedNotifications.Add(n);
                        }

                        foreach (uint oldId in SeenIds)
                        {
                            if (!currentIds.Contains(oldId))
                                removedIds.Add(oldId);
                        }

                        foreach (uint oldId in removedIds)
                            SeenIds.Remove(oldId);
                    }

                    int prevCount = Volatile.Read(ref _cachedCount);
                    if (prevCount != currentIds.Count)
                    {
                        Volatile.Write(ref _cachedCount, currentIds.Count);
                        NotificationCountChanged?.Invoke(currentIds.Count);
                    }

                    foreach (uint remId in removedIds)
                        NotificationRemoved?.Invoke(remId);

                    foreach (var added in addedNotifications.OrderBy(x => x.CreationTime))
                    {
                        if (TryParse(added) is { } entry)
                        {
                            LogService.Info("NotificationCenterService", $"New notification: app='{entry.AppName}', title='{entry.Title}', isAlarm={entry.IsAlarm}, aumid='{entry.AppUserModelId}'");
                            NewNotificationArrived?.Invoke(entry);
                        }
                    }
                }
                catch
                {
                    // Ignore transient polling errors
                }
            }
        });
    }

    private static async void OnListenerNotificationChanged(UserNotificationListener sender, UserNotificationChangedEventArgs args)
    {
        try
        {
            var rawList = await sender.GetNotificationsAsync(NotificationKinds.Toast);
            Volatile.Write(ref _cachedCount, rawList.Count);
            NotificationCountChanged?.Invoke(rawList.Count);

            if (args.ChangeKind == UserNotificationChangedKind.Added)
            {
                UserNotification? added = rawList.FirstOrDefault(n => n.Id == args.UserNotificationId);
                if (added is not null)
                {
                    bool isNew;
                    lock (SeenIds)
                        isNew = SeenIds.Add(added.Id);

                    if (isNew && TryParse(added) is { } entry)
                        NewNotificationArrived?.Invoke(entry);
                }
            }
            else if (args.ChangeKind == UserNotificationChangedKind.Removed)
            {
                lock (SeenIds)
                    SeenIds.Remove(args.UserNotificationId);
                NotificationRemoved?.Invoke(args.UserNotificationId);
            }
        }
        catch
        {
            // Ignore transient listener errors
        }
    }

    public static async Task<(bool AccessAllowed, List<AppNotificationEntry> Items)> GetNotificationsAsync()
    {
        var items = new List<AppNotificationEntry>();
        try
        {
            var listener = UserNotificationListener.Current;
            var access = listener.GetAccessStatus();
            if (access == UserNotificationListenerAccessStatus.Unspecified)
                access = await listener.RequestAccessAsync();

            if (access != UserNotificationListenerAccessStatus.Allowed)
                return (false, items);

            var rawList = await listener.GetNotificationsAsync(NotificationKinds.Toast);

            // Parse off the UI thread when many notifications are present
            HashSet<uint> dismissedSnapshot;
            lock (DismissedIds)
                dismissedSnapshot = [.. DismissedIds];

            var parsed = await Task.Run(() =>
            {
                var ids = new List<uint>(rawList.Count);
                var list = new List<AppNotificationEntry>(rawList.Count);
                var stillPresentDismissed = new HashSet<uint>();
                foreach (var n in rawList.OrderByDescending(x => x.CreationTime))
                {
                    if (dismissedSnapshot.Contains(n.Id))
                    {
                        stillPresentDismissed.Add(n.Id);
                        continue;
                    }
                    ids.Add(n.Id);
                    if (TryParse(n) is { } entry)
                        list.Add(entry);
                }
                return (ids, list, stillPresentDismissed);
            });

            lock (DismissedIds)
            {
                DismissedIds.IntersectWith(parsed.stillPresentDismissed);
            }
            lock (SeenIds)
            {
                SeenIds.Clear();
                foreach (var id in parsed.ids)
                    SeenIds.Add(id);
            }
            Volatile.Write(ref _cachedCount, parsed.ids.Count);
            NotificationCountChanged?.Invoke(parsed.ids.Count);

            return (true, parsed.list);
        }
        catch (Exception ex)
        {
            LogService.Warn("NotificationCenterService", "Failed to read notifications", ex);
            return (false, items);
        }
    }

    public static void RemoveNotification(uint id)
    {
        try
        {
            var listener = UserNotificationListener.Current;
            if (listener.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed)
            {
                listener.RemoveNotification(id);
                lock (SeenIds)
                    SeenIds.Remove(id);
                int next = Math.Max(0, Volatile.Read(ref _cachedCount) - 1);
                Volatile.Write(ref _cachedCount, next);
                NotificationCountChanged?.Invoke(next);
            }
        }
        catch { }
    }

    public static void ClearAll()
    {
        _ = ClearAllAsync();
    }

    public static async Task ClearAllAsync()
    {
        try
        {
            var listener = UserNotificationListener.Current;
            if (listener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed)
                return;

            List<uint> snapshotIds;
            lock (SeenIds)
                snapshotIds = [.. SeenIds];

            try
            {
                listener.ClearNotifications();
            }
            catch (Exception)
            {
                LogService.Info("NotificationCenterService", "ClearNotifications unavailable; using per-item removal fallback.");
            }

            // Some Windows builds / unpackaged apps ignore ClearNotifications() or only remove via RemoveNotification(id).
            IReadOnlyList<UserNotification>? remaining = null;
            try
            {
                remaining = await listener.GetNotificationsAsync(NotificationKinds.Toast);
            }
            catch { }

            var idsToRemove = remaining is not null
                ? remaining.Select(n => n.Id).Distinct().ToList()
                : snapshotIds;

            if (idsToRemove.Count > 0)
            {
                foreach (uint id in idsToRemove)
                {
                    try { listener.RemoveNotification(id); } catch { }
                }

                await Task.Delay(60);
                try
                {
                    var afterRemove = await listener.GetNotificationsAsync(NotificationKinds.Toast);
                    lock (DismissedIds)
                    {
                        foreach (var n in afterRemove)
                            DismissedIds.Add(n.Id);
                    }
                }
                catch { }
            }

            lock (SeenIds)
                SeenIds.Clear();
            Volatile.Write(ref _cachedCount, 0);
            NotificationCountChanged?.Invoke(0);
        }
        catch (Exception ex)
        {
            LogService.Warn("NotificationCenterService", "ClearAllAsync failed", ex);
        }
    }

    private static readonly HashSet<string> GenericTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "app", "application", "main", "launcher", "host", "tool", "tools",
        "windows", "microsoft", "desktop", "client", "viewer", "helper"
    };

    public static void OpenNotificationApp(AppNotificationEntry entry)
    {
        try
        {
            // Special handling for Snipping Tool: WinRT UserNotificationListener does not expose
            // the internal <toast launch="..."> URI, so match the saved screenshot by CreationTime.
            if (entry.AppUserModelId.Contains("ScreenSketch", StringComparison.OrdinalIgnoreCase) ||
                entry.AppName.Contains("Snipping", StringComparison.OrdinalIgnoreCase))
            {
                if (TryOpenMatchingScreenshot(entry.CreationTime))
                    return;
            }

            var windows = WindowTracker.GetRunningWindows();
            var procTokens = new List<string>();

            if (!string.IsNullOrWhiteSpace(entry.AppUserModelId))
            {
                string raw = entry.AppUserModelId.Trim();
                int bangIdx = raw.IndexOf('!');
                if (bangIdx > 0)
                {
                    string entryPoint = raw[(bangIdx + 1)..];
                    if (!GenericTokens.Contains(entryPoint))
                        procTokens.Add(entryPoint);

                    string pkg = raw[..bangIdx];
                    int underIdx = pkg.IndexOf('_');
                    if (underIdx > 0) pkg = pkg[..underIdx];
                    procTokens.Add(pkg);
                    int dotIdx = pkg.LastIndexOf('.');
                    if (dotIdx >= 0 && dotIdx + 1 < pkg.Length)
                    {
                        string shortPkg = pkg[(dotIdx + 1)..];
                        if (!GenericTokens.Contains(shortPkg))
                            procTokens.Add(shortPkg);
                    }
                }
                else
                {
                    string exeName = Path.GetFileNameWithoutExtension(raw);
                    if (!GenericTokens.Contains(exeName))
                        procTokens.Add(exeName);
                }
            }

            if (!string.IsNullOrWhiteSpace(entry.AppName))
            {
                string cleanApp = entry.AppName.Trim();
                procTokens.Add(cleanApp);
                procTokens.Add(cleanApp.Replace(" ", string.Empty));
            }

            foreach (string token in procTokens
                         .Where(t => !string.IsNullOrWhiteSpace(t) && t.Length >= 3 && !GenericTokens.Contains(t))
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var match = windows.FirstOrDefault(w =>
                    (!string.IsNullOrEmpty(w.ExecutablePath) &&
                     Path.GetFileNameWithoutExtension(w.ExecutablePath).Contains(token, StringComparison.OrdinalIgnoreCase)) ||
                    w.ProcessName.Contains(token, StringComparison.OrdinalIgnoreCase));

                if (match is not null)
                {
                    WindowTracker.FocusWindow(match.Handle);
                    return;
                }
            }

            // Full AppName title fallback (never partial generic words)
            if (!string.IsNullOrWhiteSpace(entry.AppName) && entry.AppName.Trim().Length >= 4)
            {
                string fullApp = entry.AppName.Trim();
                var titleMatch = windows.FirstOrDefault(w =>
                    w.Title.Contains(fullApp, StringComparison.OrdinalIgnoreCase));
                if (titleMatch is not null)
                {
                    WindowTracker.FocusWindow(titleMatch.Handle);
                    return;
                }
            }

            // 2. Launch/activate packaged/UWP app via shell:AppsFolder\{AUMID}
            if (!string.IsNullOrWhiteSpace(entry.AppUserModelId))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"shell:AppsFolder\\{entry.AppUserModelId}",
                    UseShellExecute = true
                });
                return;
            }
        }
        catch (Exception ex)
        {
            LogService.Warn("NotificationCenterService", $"OpenNotificationApp failed for '{entry.AppName}'", ex);
        }

        // 3. Fallback to Windows Notification Center
        NetworkStatusService.OpenNotificationsCenter();
    }

    public static Dictionary<uint, string> FindMatchingScreenshots(IEnumerable<AppNotificationEntry> entries)
    {
        var result = new Dictionary<uint, string>();
        try
        {
            var targets = entries
                .Where(e => e.AppUserModelId.Contains("ScreenSketch", StringComparison.OrdinalIgnoreCase) ||
                            e.AppName.Contains("Snipping", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (targets.Count == 0) return result;

            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
            if (!Directory.Exists(dir)) return result;

            var files = Directory.EnumerateFiles(dir, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase))
                .Select(f => new FileInfo(f))
                .ToList();
            if (files.Count == 0) return result;

            foreach (var entry in targets)
            {
                var targetLocal = entry.CreationTime.LocalDateTime;
                var best = files
                    .Select(fi => (File: fi, DiffSec: Math.Abs((fi.LastWriteTime - targetLocal).TotalSeconds)))
                    .Where(x => x.DiffSec <= 25)
                    .OrderBy(x => x.DiffSec)
                    .FirstOrDefault();
                if (best.File is not null)
                    result[entry.Id] = best.File.FullName;
            }
        }
        catch { }
        return result;
    }

    public static string? FindMatchingScreenshotPath(DateTimeOffset notifTime)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
            if (!Directory.Exists(dir)) return null;

            var targetLocal = notifTime.LocalDateTime;
            var best = Directory.EnumerateFiles(dir, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase))
                .Select(f => new FileInfo(f))
                .Select(fi => (File: fi, DiffSec: Math.Abs((fi.LastWriteTime - targetLocal).TotalSeconds)))
                .Where(x => x.DiffSec <= 25)
                .OrderBy(x => x.DiffSec)
                .FirstOrDefault();

            return best.File?.FullName;
        }
        catch
        {
            return null;
        }
    }

    private static bool TryOpenMatchingScreenshot(DateTimeOffset notifTime)
    {
        try
        {
            string? path = FindMatchingScreenshotPath(notifTime);
            if (string.IsNullOrWhiteSpace(path)) return false;

            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static AppNotificationEntry? TryParse(UserNotification n)
    {
        try
        {
            string appName = n.AppInfo?.DisplayInfo?.DisplayName ?? "App";
            string aumid = n.AppInfo?.AppUserModelId ?? string.Empty;
            var textElements = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements();
            var rawTexts = textElements?.Select(t => t.Text?.Trim() ?? string.Empty)
                .Where(t => !string.IsNullOrEmpty(t))
                .ToList() ?? [];

            var texts = rawTexts
                .Where(t => !t.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (texts.Count == 0 && rawTexts.Count > 0)
            {
                string cleaned = CleanMsResourceText(rawTexts[0]);
                if (!string.IsNullOrWhiteSpace(cleaned))
                    texts.Add(cleaned);
            }

            string title = texts.Count > 0 ? texts[0] : appName;
            string body = texts.Count > 1 ? string.Join(" — ", texts.Skip(1)) : string.Empty;
            bool isAlarm = aumid.Contains("WindowsAlarms", StringComparison.OrdinalIgnoreCase) ||
                           rawTexts.Any(t => t.Contains("Alarm", StringComparison.OrdinalIgnoreCase));

            return new AppNotificationEntry(
                n.Id,
                appName,
                title,
                body,
                n.CreationTime,
                FormatRelativeTime(n.CreationTime),
                aumid,
                isAlarm);
        }
        catch
        {
            return null;
        }
    }

    private static string CleanMsResourceText(string raw)
    {
        if (!raw.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
            return raw;

        string s = raw["ms-resource:".Length..].TrimStart('/');
        string last = s.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        last = last.Replace("Button", string.Empty, StringComparison.OrdinalIgnoreCase)
                   .Replace("Text", string.Empty, StringComparison.OrdinalIgnoreCase)
                   .Trim();
        return string.IsNullOrWhiteSpace(last) ? "Notification" : last;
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
