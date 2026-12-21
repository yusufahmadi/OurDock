using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using OurDock.Models;
using OurDock.Native;

namespace OurDock.Services;

public static class TelegramTokenProtection
{
    private const string Prefix = "dpapi:";

    [StructLayout(LayoutKind.Sequential)]
    private struct DATA_BLOB
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DATA_BLOB pDataIn,
        string? szDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        ref DATA_BLOB pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DATA_BLOB pDataIn,
        IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        ref DATA_BLOB pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public static string Protect(string? plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
            return string.Empty;

        string trimmed = plainText.Trim();
        if (trimmed.StartsWith(Prefix, StringComparison.Ordinal))
            return trimmed;

        try
        {
            byte[] inputBytes = Encoding.UTF8.GetBytes(trimmed);
            var inBlob = new DATA_BLOB
            {
                cbData = inputBytes.Length,
                pbData = Marshal.AllocHGlobal(inputBytes.Length)
            };
            var outBlob = new DATA_BLOB();
            try
            {
                Marshal.Copy(inputBytes, 0, inBlob.pbData, inputBytes.Length);
                const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;
                if (!CryptProtectData(ref inBlob, "OurDockTelegramToken", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref outBlob))
                    return trimmed;

                byte[] protectedBytes = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, protectedBytes, 0, outBlob.cbData);
                return Prefix + Convert.ToBase64String(protectedBytes);
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
                if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
            }
        }
        catch
        {
            return trimmed;
        }
    }

    public static string Unprotect(string? storedText)
    {
        if (string.IsNullOrWhiteSpace(storedText))
            return string.Empty;

        string trimmed = storedText.Trim();
        if (!trimmed.StartsWith(Prefix, StringComparison.Ordinal))
            return trimmed;

        try
        {
            byte[] protectedBytes = Convert.FromBase64String(trimmed[Prefix.Length..]);
            var inBlob = new DATA_BLOB
            {
                cbData = protectedBytes.Length,
                pbData = Marshal.AllocHGlobal(protectedBytes.Length)
            };
            var outBlob = new DATA_BLOB();
            try
            {
                Marshal.Copy(protectedBytes, 0, inBlob.pbData, protectedBytes.Length);
                const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;
                if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref outBlob))
                    return string.Empty;

                byte[] plainBytes = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, plainBytes, 0, outBlob.cbData);
                return Encoding.UTF8.GetString(plainBytes);
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
                if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
            }
        }
        catch
        {
            return string.Empty;
        }
    }
}

public static class TelegramBotService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(40)
    };

    private static readonly object SyncLock = new();
    private static CancellationTokenSource? _cts;
    private static DockConfig _config = new();
    private static string _activeToken = string.Empty;
    private static long _updateOffset;
    private static bool _startupAlertSent;
    private static bool _lowBatteryAlertSent;
    private static DateTime _lastBatteryCheckUtc = DateTime.MinValue;
    private static readonly SystemStatusService StatusService = new();
    private static readonly ConcurrentDictionary<string, PendingAction> PendingActions = new();

    private sealed record PendingAction(string ActionKey, string Argument, long ChatId, DateTime ExpiresUtc);

    public static event Action? StatusChanged;

    public static bool IsConnected { get; private set; }
    public static string BotUsername { get; private set; } = string.Empty;
    public static string StatusMessage { get; private set; } = "Disabled";

    public static void StartOrReload(DockConfig config)
    {
        string token = TelegramTokenProtection.Unprotect(config.TelegramBotToken);

        lock (SyncLock)
        {
            _config = config;
            StopInternal();

            if (!config.EnableTelegramBot)
            {
                SetStatus(false, string.Empty, "Disabled");
                return;
            }

            if (string.IsNullOrWhiteSpace(token))
            {
                SetStatus(false, string.Empty, "Bot token is empty");
                return;
            }

            _activeToken = token;
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            SetStatus(false, string.Empty, "Connecting...");

            NotificationCenterService.NewNotificationArrived -= OnNewWindowsNotification;
            NotificationCenterService.NewNotificationArrived += OnNewWindowsNotification;

            _ = Task.Run(() => RunPollingLoopAsync(token, ct), ct);
        }
    }

    public static void Stop()
    {
        lock (SyncLock)
        {
            NotificationCenterService.NewNotificationArrived -= OnNewWindowsNotification;
            StopInternal();
            SetStatus(false, string.Empty, "Stopped");
        }
    }

    private static void StopInternal()
    {
        try
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }
        catch
        {
            // Ignore cancellation errors
        }
        _cts = null;
        _activeToken = string.Empty;
    }

    private static void SetStatus(bool connected, string username, string message)
    {
        IsConnected = connected;
        BotUsername = username;
        StatusMessage = message;
        StatusChanged?.Invoke();
    }

    public static async Task<(bool Ok, string UsernameOrError)> TestConnectionAsync(string token)
    {
        string clean = TelegramTokenProtection.Unprotect(token);
        if (string.IsNullOrWhiteSpace(clean))
            return (false, "Token is empty");

        try
        {
            using var resp = await Http.GetAsync($"https://api.telegram.org/bot{clean}/getMe");
            string body = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.TryGetProperty("ok", out var okProp) && okProp.GetBoolean()
                && root.TryGetProperty("result", out var result))
            {
                string uname = result.TryGetProperty("username", out var u) ? u.GetString() ?? "bot" : "bot";
                return (true, "@" + uname);
            }

            string desc = root.TryGetProperty("description", out var d) ? d.GetString() ?? "Invalid token" : "Invalid token";
            return (false, desc);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static async Task<(bool Ok, long ChatId, string SenderName, string Error)> DetectLatestChatIdAsync(string token)
    {
        string clean = TelegramTokenProtection.Unprotect(token);
        if (string.IsNullOrWhiteSpace(clean))
            return (false, 0, string.Empty, "Token is empty");

        try
        {
            using var resp = await Http.GetAsync($"https://api.telegram.org/bot{clean}/getUpdates?limit=20&timeout=0");
            string body = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (!root.TryGetProperty("ok", out var okProp) || !okProp.GetBoolean())
            {
                string desc = root.TryGetProperty("description", out var d) ? d.GetString() ?? "API error" : "API error";
                return (false, 0, string.Empty, desc);
            }

            if (!root.TryGetProperty("result", out var results) || results.GetArrayLength() == 0)
                return (false, 0, string.Empty, "No recent messages found. Send /start to your bot in Telegram first.");

            JsonElement? lastChat = null;
            for (int i = results.GetArrayLength() - 1; i >= 0; i--)
            {
                var item = results[i];
                if (item.TryGetProperty("message", out var msg) && msg.TryGetProperty("chat", out var chat))
                {
                    lastChat = chat;
                    break;
                }
                if (item.TryGetProperty("callback_query", out var cq)
                    && cq.TryGetProperty("message", out var cmsg)
                    && cmsg.TryGetProperty("chat", out var cchat))
                {
                    lastChat = cchat;
                    break;
                }
            }

            if (lastChat is null || !lastChat.Value.TryGetProperty("id", out var idProp))
                return (false, 0, string.Empty, "No chat message found. Send /start to your bot first.");

            long chatId = idProp.GetInt64();
            string name = lastChat.Value.TryGetProperty("username", out var un) ? "@" + un.GetString()
                : lastChat.Value.TryGetProperty("first_name", out var fn) ? fn.GetString() ?? "User"
                : "User";
            return (true, chatId, name, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, 0, string.Empty, ex.Message);
        }
    }

    public static async Task<(bool Ok, string Error)> SendTestMessageAsync(string token, long chatId)
    {
        string clean = TelegramTokenProtection.Unprotect(token);
        if (string.IsNullOrWhiteSpace(clean))
            return (false, "Token is empty");

        try
        {
            await SendMessageAsync(
                clean,
                chatId,
                $"✅ <b>OurDock Remote Connected</b>\nHost: <code>{HtmlEncode(Environment.MachineName)}</code>\nUser: <code>{HtmlEncode(Environment.UserName)}</code>",
                BuildMainMenuKeyboard());
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static async Task RunPollingLoopAsync(string token, CancellationToken ct)
    {
        int backoffSeconds = 2;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!IsConnected)
                {
                    var (ok, usernameOrErr) = await TestConnectionAsync(token);
                    if (!ok)
                    {
                        SetStatus(false, string.Empty, $"Error: {usernameOrErr}");
                        await Task.Delay(TimeSpan.FromSeconds(backoffSeconds), ct);
                        backoffSeconds = Math.Min(30, backoffSeconds * 2);
                        continue;
                    }

                    SetStatus(true, usernameOrErr, $"Connected as {usernameOrErr}");
                    backoffSeconds = 2;
                    await RegisterBotCommandsAsync(token, ct);

                    if (!_startupAlertSent && _config.TelegramNotifyOnStartup && _config.TelegramAllowedChatIds.Count > 0)
                    {
                        _startupAlertSent = true;
                        string onlineText = $"🟢 <b>{HtmlEncode(Environment.MachineName)}</b> is online.\n" +
                                            $"User: <code>{HtmlEncode(Environment.UserName)}</code>\n" +
                                            $"Time: {DateTime.Now:HH:mm:ss}";
                        foreach (long cid in _config.TelegramAllowedChatIds.Distinct())
                        {
                            try { await SendMessageAsync(token, cid, onlineText, BuildMainMenuKeyboard()); } catch { }
                        }
                    }
                }

                await CheckLowBatteryAlertAsync(token);

                string url = $"https://api.telegram.org/bot{token}/getUpdates?offset={_updateOffset}&timeout=25&allowed_updates=%5B%22message%22,%22callback_query%22%5D";
                using var resp = await Http.GetAsync(url, ct);
                string body = await resp.Content.ReadAsStringAsync(ct);

                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if (!root.TryGetProperty("ok", out var okEl) || !okEl.GetBoolean())
                {
                    string desc = root.TryGetProperty("description", out var d) ? d.GetString() ?? "API error" : "API error";
                    SetStatus(false, BotUsername, $"API error: {desc}");
                    await Task.Delay(TimeSpan.FromSeconds(5), ct);
                    continue;
                }

                if (root.TryGetProperty("result", out var updates))
                {
                    foreach (var upd in updates.EnumerateArray())
                    {
                        if (upd.TryGetProperty("update_id", out var uid))
                            _updateOffset = Math.Max(_updateOffset, uid.GetInt64() + 1);

                        await ProcessUpdateAsync(token, upd);
                    }
                }

                backoffSeconds = 2;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                SetStatus(false, BotUsername, $"Offline / reconnecting ({ex.GetType().Name})");
                LogService.Warn("Telegram", $"Polling error: {ex.Message}");
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(backoffSeconds), ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                backoffSeconds = Math.Min(30, backoffSeconds * 2);
            }
        }
    }

    private static async Task CheckLowBatteryAlertAsync(string token)
    {
        int threshold = _config.TelegramLowBatteryAlertPercent;
        if (threshold <= 0 || _config.TelegramAllowedChatIds.Count == 0)
            return;

        if ((DateTime.UtcNow - _lastBatteryCheckUtc).TotalSeconds < 60)
            return;
        _lastBatteryCheckUtc = DateTime.UtcNow;

        var snap = StatusService.Sample();
        if (snap.BatteryPercent is null) return;

        if (!snap.IsCharging && snap.BatteryPercent.Value <= threshold)
        {
            if (!_lowBatteryAlertSent)
            {
                _lowBatteryAlertSent = true;
                string msg = $"🪫 <b>Low Battery Alert</b> ({HtmlEncode(Environment.MachineName)})\n" +
                             $"Battery: <b>{snap.BatteryPercent.Value}%</b> (On Battery)";
                foreach (long cid in _config.TelegramAllowedChatIds.Distinct())
                {
                    try { await SendMessageAsync(token, cid, msg, BuildMainMenuKeyboard()); } catch { }
                }
            }
        }
        else if (snap.IsCharging || snap.BatteryPercent.Value > threshold + 5)
        {
            _lowBatteryAlertSent = false;
        }
    }

    private static void OnNewWindowsNotification(AppNotificationEntry entry)
    {
        var cfg = _config;
        string token = _activeToken;
        if (!cfg.EnableTelegramBot || !cfg.TelegramForwardNotifications || string.IsNullOrWhiteSpace(token))
            return;
        if (cfg.TelegramAllowedChatIds.Count == 0)
            return;
        if (cfg.NotificationDoNotDisturb)
            return;
        if (cfg.MutedNotificationApps.Any(m => string.Equals(m, entry.AppName, StringComparison.OrdinalIgnoreCase)))
            return;

        _ = Task.Run(async () =>
        {
            string text = $"🔔 <b>{HtmlEncode(entry.AppName)}</b>\n" +
                          (string.IsNullOrWhiteSpace(entry.Title) ? "" : $"<b>{HtmlEncode(entry.Title)}</b>\n") +
                          HtmlEncode(entry.Body);
            foreach (long cid in cfg.TelegramAllowedChatIds.Distinct())
            {
                try { await SendMessageAsync(token, cid, text); } catch { }
            }
        });
    }

    private static bool IsAuthorized(long chatId)
        => _config.TelegramAllowedChatIds.Contains(chatId);

    private static async Task ProcessUpdateAsync(string token, JsonElement upd)
    {
        if (upd.TryGetProperty("message", out var msg))
        {
            if (!msg.TryGetProperty("chat", out var chat) || !chat.TryGetProperty("id", out var chatIdEl))
                return;
            long chatId = chatIdEl.GetInt64();
            if (!IsAuthorized(chatId))
            {
                LogService.Warn("Telegram", $"Ignored message from unauthorized chatId={chatId}");
                return;
            }

            string text = msg.TryGetProperty("text", out var txtEl) ? txtEl.GetString() ?? string.Empty : string.Empty;
            if (string.IsNullOrWhiteSpace(text)) return;

            await HandleCommandAsync(token, chatId, text.Trim());
            return;
        }

        if (upd.TryGetProperty("callback_query", out var cq))
        {
            string cqId = cq.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
            if (!cq.TryGetProperty("message", out var cmsg)
                || !cmsg.TryGetProperty("chat", out var cchat)
                || !cchat.TryGetProperty("id", out var cchatIdEl)
                || !cmsg.TryGetProperty("message_id", out var msgIdEl))
            {
                return;
            }

            long chatId = cchatIdEl.GetInt64();
            int messageId = msgIdEl.GetInt32();
            if (!IsAuthorized(chatId))
            {
                await AnswerCallbackQueryAsync(token, cqId, "Unauthorized", showAlert: true);
                return;
            }

            string data = cq.TryGetProperty("data", out var dataEl) ? dataEl.GetString() ?? string.Empty : string.Empty;
            await HandleCallbackAsync(token, cqId, chatId, messageId, data);
        }
    }

    private static async Task HandleCommandAsync(string token, long chatId, string rawText)
    {
        string[] parts = rawText.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string cmd = parts[0].ToLowerInvariant();
        int atIdx = cmd.IndexOf('@');
        if (atIdx > 0) cmd = cmd[..atIdx];
        string arg = parts.Length > 1 ? parts[1].Trim() : string.Empty;

        switch (cmd)
        {
            case "/start":
            case "/menu":
            case "/help":
                await SendMessageAsync(token, chatId, BuildMainMenuText(), BuildMainMenuKeyboard());
                break;

            case "/status":
                if (!EnsurePerm(_config.TelegramAllowMonitoring, token, chatId)) return;
                await SendMessageAsync(token, chatId, BuildStatusText(), BuildStatusKeyboard());
                break;

            case "/top":
            case "/processes":
                if (!EnsurePerm(_config.TelegramAllowMonitoring, token, chatId)) return;
                await SendMessageAsync(token, chatId, BuildTopProcessesText(), BuildTopProcessesKeyboard());
                break;

            case "/screenshot":
            case "/ss":
                if (!EnsurePerm(_config.TelegramAllowScreenshot, token, chatId)) return;
                await SendScreenshotAsync(token, chatId);
                break;

            case "/media":
                if (!EnsurePerm(_config.TelegramAllowMediaAndAudio, token, chatId)) return;
                await SendMessageAsync(token, chatId, await BuildMediaTextAsync(), BuildMediaKeyboard());
                break;

            case "/vol":
                if (!EnsurePerm(_config.TelegramAllowMediaAndAudio, token, chatId)) return;
                if (int.TryParse(arg, out int volPct))
                {
                    AudioService.SetVolumePercent(Math.Clamp(volPct, 0, 100));
                }
                await SendMessageAsync(token, chatId, BuildAudioBrightnessText(), BuildAudioBrightnessKeyboard());
                break;

            case "/mute":
                if (!EnsurePerm(_config.TelegramAllowMediaAndAudio, token, chatId)) return;
                AudioService.SetMuted(!AudioService.IsMuted());
                await SendMessageAsync(token, chatId, BuildAudioBrightnessText(), BuildAudioBrightnessKeyboard());
                break;

            case "/brightness":
                if (!EnsurePerm(_config.TelegramAllowMediaAndAudio, token, chatId)) return;
                if (int.TryParse(arg, out int brPct))
                {
                    BrightnessService.SetBrightnessPercent(Math.Clamp(brPct, 0, 100));
                }
                await SendMessageAsync(token, chatId, BuildAudioBrightnessText(), BuildAudioBrightnessKeyboard());
                break;

            case "/apps":
                if (!EnsurePerm(_config.TelegramAllowAppControl, token, chatId)) return;
                await SendMessageAsync(token, chatId, BuildOpenAppsText(), BuildOpenAppsKeyboard());
                break;

            case "/kill":
                if (!EnsurePerm(_config.TelegramAllowAppControl, token, chatId)) return;
                if (string.IsNullOrWhiteSpace(arg))
                {
                    await SendMessageAsync(token, chatId, "Usage: <code>/kill notepad</code>");
                    return;
                }
                await RequestOrExecuteConfirmationAsync(token, chatId, null, "kill", arg,
                    $"⚠️ Terminate all processes matching <code>{HtmlEncode(arg)}</code>?");
                break;

            case "/lock":
                if (!EnsurePerm(_config.TelegramAllowPowerControl, token, chatId)) return;
                PowerService.LockScreen();
                await SendMessageAsync(token, chatId, "🔒 Screen locked.", BuildPowerKeyboard());
                break;

            case "/screenoff":
                if (!EnsurePerm(_config.TelegramAllowPowerControl, token, chatId)) return;
                PowerService.TurnOffMonitor();
                await SendMessageAsync(token, chatId, "🖥️ Monitor turned off.", BuildPowerKeyboard());
                break;

            case "/sleep":
                if (!EnsurePerm(_config.TelegramAllowPowerControl, token, chatId)) return;
                await RequestOrExecuteConfirmationAsync(token, chatId, null, "sleep", "",
                    "🌙 Put laptop to <b>Sleep</b> now?");
                break;

            case "/restart":
                if (!EnsurePerm(_config.TelegramAllowPowerControl, token, chatId)) return;
                await RequestOrExecuteConfirmationAsync(token, chatId, null, "restart", "",
                    "🔄 <b>Restart</b> laptop now?");
                break;

            case "/shutdown":
                if (!EnsurePerm(_config.TelegramAllowPowerControl, token, chatId)) return;
                int minutes = 0;
                if (!string.IsNullOrWhiteSpace(arg) && int.TryParse(arg, out int parsedMin) && parsedMin > 0)
                    minutes = Math.Clamp(parsedMin, 1, 1440);
                string prompt = minutes > 0
                    ? $"⏻ Schedule <b>Shut Down</b> in <b>{minutes} minute(s)</b>?"
                    : "⏻ <b>Shut Down</b> laptop immediately?";
                await RequestOrExecuteConfirmationAsync(token, chatId, null, "shutdown", minutes.ToString(), prompt);
                break;

            case "/cancelshutdown":
                if (!EnsurePerm(_config.TelegramAllowPowerControl, token, chatId)) return;
                PowerService.CancelScheduledShutdown();
                await SendMessageAsync(token, chatId, "✅ Scheduled shutdown cancelled (if any).", BuildPowerKeyboard());
                break;

            case "/wallpaper":
                var collection = WallpaperService.GetCollection(_config, 100);
                if (collection.Count > 0)
                {
                    string nextWp = collection[Random.Shared.Next(collection.Count)];
                    WallpaperService.ApplyAndSync(_config, null, nextWp);
                    await SendMessageAsync(token, chatId, $"🖼 Wallpaper changed to <code>{HtmlEncode(Path.GetFileName(nextWp))}</code>.");
                }
                else
                {
                    await SendMessageAsync(token, chatId, "⚠️ No wallpapers found in configured folder.");
                }
                break;

            default:
                await SendMessageAsync(token, chatId, "Unknown command. Choose an option below:", BuildMainMenuKeyboard());
                break;
        }
    }

    private static async Task HandleCallbackAsync(string token, string cqId, long chatId, int messageId, string data)
    {
        switch (data)
        {
            case "menu":
                await AnswerCallbackQueryAsync(token, cqId);
                await EditMessageAsync(token, chatId, messageId, BuildMainMenuText(), BuildMainMenuKeyboard());
                break;

            case "status":
            case "status_refresh":
                if (!EnsurePermCallback(_config.TelegramAllowMonitoring, token, cqId)) return;
                await AnswerCallbackQueryAsync(token, cqId, "Status updated");
                await EditMessageAsync(token, chatId, messageId, BuildStatusText(), BuildStatusKeyboard());
                break;

            case "top":
            case "top_refresh":
                if (!EnsurePermCallback(_config.TelegramAllowMonitoring, token, cqId)) return;
                await AnswerCallbackQueryAsync(token, cqId, "Processes updated");
                await EditMessageAsync(token, chatId, messageId, BuildTopProcessesText(), BuildTopProcessesKeyboard());
                break;

            case "ss":
                if (!EnsurePermCallback(_config.TelegramAllowScreenshot, token, cqId)) return;
                await AnswerCallbackQueryAsync(token, cqId, "Capturing screen...");
                await SendScreenshotAsync(token, chatId);
                break;

            case "media":
            case "media_refresh":
                if (!EnsurePermCallback(_config.TelegramAllowMediaAndAudio, token, cqId)) return;
                await AnswerCallbackQueryAsync(token, cqId);
                await EditMessageAsync(token, chatId, messageId, await BuildMediaTextAsync(), BuildMediaKeyboard());
                break;

            case "media_prev":
                if (!EnsurePermCallback(_config.TelegramAllowMediaAndAudio, token, cqId)) return;
                SystemStatusService.SendMediaKey(Win32.VK_MEDIA_PREV_TRACK);
                await AnswerCallbackQueryAsync(token, cqId, "⏮ Previous");
                await Task.Delay(250);
                await EditMessageAsync(token, chatId, messageId, await BuildMediaTextAsync(), BuildMediaKeyboard());
                break;

            case "media_playpause":
                if (!EnsurePermCallback(_config.TelegramAllowMediaAndAudio, token, cqId)) return;
                SystemStatusService.SendMediaKey(Win32.VK_MEDIA_PLAY_PAUSE);
                await AnswerCallbackQueryAsync(token, cqId, "⏯ Play/Pause");
                await Task.Delay(250);
                await EditMessageAsync(token, chatId, messageId, await BuildMediaTextAsync(), BuildMediaKeyboard());
                break;

            case "media_next":
                if (!EnsurePermCallback(_config.TelegramAllowMediaAndAudio, token, cqId)) return;
                SystemStatusService.SendMediaKey(Win32.VK_MEDIA_NEXT_TRACK);
                await AnswerCallbackQueryAsync(token, cqId, "⏭ Next");
                await Task.Delay(250);
                await EditMessageAsync(token, chatId, messageId, await BuildMediaTextAsync(), BuildMediaKeyboard());
                break;

            case "audio_menu":
                if (!EnsurePermCallback(_config.TelegramAllowMediaAndAudio, token, cqId)) return;
                await AnswerCallbackQueryAsync(token, cqId);
                await EditMessageAsync(token, chatId, messageId, BuildAudioBrightnessText(), BuildAudioBrightnessKeyboard());
                break;

            case "vol_down":
                if (!EnsurePermCallback(_config.TelegramAllowMediaAndAudio, token, cqId)) return;
                AudioService.SetVolumePercent(Math.Max(0, AudioService.GetVolumePercent() - 10));
                await AnswerCallbackQueryAsync(token, cqId, $"Volume {AudioService.GetVolumePercent()}%");
                await EditMessageAsync(token, chatId, messageId, BuildAudioBrightnessText(), BuildAudioBrightnessKeyboard());
                break;

            case "vol_up":
                if (!EnsurePermCallback(_config.TelegramAllowMediaAndAudio, token, cqId)) return;
                AudioService.SetVolumePercent(Math.Min(100, AudioService.GetVolumePercent() + 10));
                await AnswerCallbackQueryAsync(token, cqId, $"Volume {AudioService.GetVolumePercent()}%");
                await EditMessageAsync(token, chatId, messageId, BuildAudioBrightnessText(), BuildAudioBrightnessKeyboard());
                break;

            case "vol_mute":
                if (!EnsurePermCallback(_config.TelegramAllowMediaAndAudio, token, cqId)) return;
                AudioService.SetMuted(!AudioService.IsMuted());
                await AnswerCallbackQueryAsync(token, cqId, AudioService.IsMuted() ? "Muted" : "Unmuted");
                await EditMessageAsync(token, chatId, messageId, BuildAudioBrightnessText(), BuildAudioBrightnessKeyboard());
                break;

            case "br_down":
                if (!EnsurePermCallback(_config.TelegramAllowMediaAndAudio, token, cqId)) return;
                {
                    int cur = BrightnessService.GetBrightnessPercent() ?? 50;
                    BrightnessService.SetBrightnessPercent(Math.Max(0, cur - 10));
                    await AnswerCallbackQueryAsync(token, cqId, $"Brightness {Math.Max(0, cur - 10)}%");
                    await EditMessageAsync(token, chatId, messageId, BuildAudioBrightnessText(), BuildAudioBrightnessKeyboard());
                }
                break;

            case "br_up":
                if (!EnsurePermCallback(_config.TelegramAllowMediaAndAudio, token, cqId)) return;
                {
                    int cur = BrightnessService.GetBrightnessPercent() ?? 50;
                    BrightnessService.SetBrightnessPercent(Math.Min(100, cur + 10));
                    await AnswerCallbackQueryAsync(token, cqId, $"Brightness {Math.Min(100, cur + 10)}%");
                    await EditMessageAsync(token, chatId, messageId, BuildAudioBrightnessText(), BuildAudioBrightnessKeyboard());
                }
                break;

            case "apps":
                if (!EnsurePermCallback(_config.TelegramAllowAppControl, token, cqId)) return;
                await AnswerCallbackQueryAsync(token, cqId);
                await EditMessageAsync(token, chatId, messageId, BuildOpenAppsText(), BuildOpenAppsKeyboard());
                break;

            case "power_menu":
                if (!EnsurePermCallback(_config.TelegramAllowPowerControl, token, cqId)) return;
                await AnswerCallbackQueryAsync(token, cqId);
                await EditMessageAsync(token, chatId, messageId,
                    $"⚡ <b>Power Control</b> — <code>{HtmlEncode(Environment.MachineName)}</code>\nChoose an action:",
                    BuildPowerKeyboard());
                break;

            case "pwr_lock":
                if (!EnsurePermCallback(_config.TelegramAllowPowerControl, token, cqId)) return;
                PowerService.LockScreen();
                await AnswerCallbackQueryAsync(token, cqId, "🔒 Locked");
                break;

            case "pwr_screenoff":
                if (!EnsurePermCallback(_config.TelegramAllowPowerControl, token, cqId)) return;
                PowerService.TurnOffMonitor();
                await AnswerCallbackQueryAsync(token, cqId, "🖥️ Monitor turned off");
                break;

            case "pwr_sleep":
                if (!EnsurePermCallback(_config.TelegramAllowPowerControl, token, cqId)) return;
                await AnswerCallbackQueryAsync(token, cqId);
                await RequestOrExecuteConfirmationAsync(token, chatId, messageId, "sleep", "", "🌙 Put laptop to <b>Sleep</b> now?");
                break;

            case "pwr_restart":
                if (!EnsurePermCallback(_config.TelegramAllowPowerControl, token, cqId)) return;
                await AnswerCallbackQueryAsync(token, cqId);
                await RequestOrExecuteConfirmationAsync(token, chatId, messageId, "restart", "", "🔄 <b>Restart</b> laptop now?");
                break;

            case "pwr_shutdown":
                if (!EnsurePermCallback(_config.TelegramAllowPowerControl, token, cqId)) return;
                await AnswerCallbackQueryAsync(token, cqId);
                await RequestOrExecuteConfirmationAsync(token, chatId, messageId, "shutdown", "0", "⏻ <b>Shut Down</b> laptop immediately?");
                break;

            case "pwr_shutdown_30":
                if (!EnsurePermCallback(_config.TelegramAllowPowerControl, token, cqId)) return;
                await AnswerCallbackQueryAsync(token, cqId);
                await RequestOrExecuteConfirmationAsync(token, chatId, messageId, "shutdown", "30", "⏰ Schedule <b>Shut Down</b> in <b>30 minutes</b>?");
                break;

            case "pwr_cancel_shutdown":
                if (!EnsurePermCallback(_config.TelegramAllowPowerControl, token, cqId)) return;
                PowerService.CancelScheduledShutdown();
                await AnswerCallbackQueryAsync(token, cqId, "Cancelled scheduled shutdown");
                break;

            default:
                if (data.StartsWith("confirm:", StringComparison.Ordinal))
                {
                    string key = data["confirm:".Length..];
                    if (!PendingActions.TryRemove(key, out var pending) || pending.ChatId != chatId || pending.ExpiresUtc < DateTime.UtcNow)
                    {
                        await AnswerCallbackQueryAsync(token, cqId, "Confirmation expired", showAlert: true);
                        await EditMessageAsync(token, chatId, messageId, "⏱️ Confirmation expired.", BuildMainMenuKeyboard());
                        return;
                    }

                    await AnswerCallbackQueryAsync(token, cqId, "Executing...");
                    string resultText = ExecutePendingAction(pending);
                    await EditMessageAsync(token, chatId, messageId, resultText, BuildMainMenuKeyboard());
                }
                else if (data.StartsWith("cancel:", StringComparison.Ordinal))
                {
                    string key = data["cancel:".Length..];
                    PendingActions.TryRemove(key, out _);
                    await AnswerCallbackQueryAsync(token, cqId, "Cancelled");
                    await EditMessageAsync(token, chatId, messageId, "❌ Action cancelled.", BuildMainMenuKeyboard());
                }
                break;
        }
    }

    private static async Task RequestOrExecuteConfirmationAsync(
        string token, long chatId, int? messageId, string actionKey, string arg, string promptHtml)
    {
        if (!_config.TelegramConfirmPowerActions)
        {
            string result = ExecutePendingAction(new PendingAction(actionKey, arg, chatId, DateTime.UtcNow.AddMinutes(1)));
            if (messageId is not null)
                await EditMessageAsync(token, chatId, messageId.Value, result, BuildMainMenuKeyboard());
            else
                await SendMessageAsync(token, chatId, result, BuildMainMenuKeyboard());
            return;
        }

        string tokenKey = Guid.NewGuid().ToString("N")[..10];
        PendingActions[tokenKey] = new PendingAction(actionKey, arg, chatId, DateTime.UtcNow.AddSeconds(60));
        var kb = new object[][]
        {
            [
                new { text = "✅ Ya, Lanjutkan", callback_data = $"confirm:{tokenKey}" },
                new { text = "❌ Batal", callback_data = $"cancel:{tokenKey}" }
            ]
        };

        if (messageId is not null)
            await EditMessageAsync(token, chatId, messageId.Value, promptHtml, kb);
        else
            await SendMessageAsync(token, chatId, promptHtml, kb);
    }

    private static string ExecutePendingAction(PendingAction action)
    {
        switch (action.ActionKey)
        {
            case "sleep":
                _ = Task.Run(async () => { await Task.Delay(500); PowerService.Sleep(); });
                return "🌙 Putting laptop to sleep...";

            case "restart":
                _ = Task.Run(async () => { await Task.Delay(500); PowerService.RestartWindowsDirect(0); });
                return "🔄 Restarting laptop now...";

            case "shutdown":
                int mins = int.TryParse(action.Argument, out int m) ? m : 0;
                int secs = mins * 60;
                _ = Task.Run(async () => { await Task.Delay(500); PowerService.ShutDownWindowsDirect(secs); });
                return mins > 0
                    ? $"⏰ Laptop scheduled to shut down in <b>{mins} minute(s)</b>.\nSend /cancelshutdown to cancel."
                    : "⏻ Shutting down laptop now...";

            case "kill":
                string target = action.Argument.Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
                int killed = 0;
                foreach (var proc in Process.GetProcessesByName(target))
                {
                    try
                    {
                        proc.Kill(entireProcessTree: true);
                        killed++;
                    }
                    catch { }
                    finally { proc.Dispose(); }
                }
                return killed > 0
                    ? $"✅ Terminated <b>{killed}</b> process(es) matching <code>{HtmlEncode(target)}</code>."
                    : $"⚠️ No running process found matching <code>{HtmlEncode(target)}</code>.";

            default:
                return "Unknown action.";
        }
    }

    private static bool EnsurePerm(bool allowed, string token, long chatId)
    {
        if (allowed) return true;
        _ = SendMessageAsync(token, chatId, "⛔ This command category is disabled in OurDock Settings.");
        return false;
    }

    private static bool EnsurePermCallback(bool allowed, string token, string cqId)
    {
        if (allowed) return true;
        _ = AnswerCallbackQueryAsync(token, cqId, "Disabled in OurDock Settings", showAlert: true);
        return false;
    }

    private static string BuildMainMenuText()
    {
        return $"🖥️ <b>OurDock Remote</b> — <code>{HtmlEncode(Environment.MachineName)}</code>\n" +
               $"Choose an action below or use commands (/status, /screenshot, /media, /apps, /lock, /shutdown):";
    }

    private static object[][] BuildMainMenuKeyboard() =>
    [
        [
            new { text = "📊 Status", callback_data = "status" },
            new { text = "📷 Screenshot", callback_data = "ss" }
        ],
        [
            new { text = "🎵 Media", callback_data = "media" },
            new { text = "🔊 Vol & Screen", callback_data = "audio_menu" }
        ],
        [
            new { text = "🪟 Open Apps", callback_data = "apps" },
            new { text = "⚡ Power Menu", callback_data = "power_menu" }
        ]
    ];

    private static string BuildStatusText()
    {
        var d = StatusService.SampleDetailed();
        var s = StatusService.Sample();
        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var sb = new StringBuilder();
        sb.AppendLine($"📊 <b>System Status — {HtmlEncode(Environment.MachineName)}</b>");
        sb.AppendLine($"• <b>CPU:</b> {d.CpuPercent}% (<code>{HtmlEncode(d.CpuName)}</code>)");
        sb.AppendLine($"• <b>RAM:</b> {d.RamPercent}% ({d.RamUsedGb:F1} / {d.RamTotalGb:F1} GB)");
        if (d.GpuPercent is not null)
            sb.AppendLine($"• <b>GPU:</b> {d.GpuPercent}% (<code>{HtmlEncode(d.GpuName)}</code>)");
        if (s.BatteryPercent is not null)
            sb.AppendLine($"• <b>Battery:</b> {s.BatteryPercent}% {(s.IsCharging ? "⚡ Charging" : "🔋 On Battery")}");
        sb.AppendLine($"• <b>Network:</b> {HtmlEncode(d.NetworkLabel)} (↓ {HtmlEncode(d.NetworkDownSpeed)} | ↑ {HtmlEncode(d.NetworkUpSpeed)})");
        sb.AppendLine($"• <b>Uptime:</b> {(int)uptime.TotalHours}h {uptime.Minutes}m");
        if (d.Drives.Count > 0)
        {
            sb.AppendLine("• <b>Disks:</b>");
            foreach (var drv in d.Drives.Take(4))
                sb.AppendLine($"   <code>{HtmlEncode(drv.Name)}</code> {drv.UsedPercent}% ({drv.UsedGb:F0}/{drv.TotalGb:F0} GB)");
        }
        return sb.ToString();
    }

    private static object[][] BuildStatusKeyboard() =>
    [
        [
            new { text = "🔄 Refresh", callback_data = "status_refresh" },
            new { text = "📈 Top Processes", callback_data = "top" }
        ],
        [
            new { text = "🏠 Menu", callback_data = "menu" }
        ]
    ];

    private static string BuildTopProcessesText()
    {
        var procs = SystemStatusService.GetTopProcesses(sortByCpu: true, count: 10);
        var sb = new StringBuilder();
        sb.AppendLine("📈 <b>Top Processes (by CPU)</b>");
        if (procs.Count == 0)
        {
            sb.AppendLine("No process data available.");
        }
        else
        {
            int idx = 1;
            foreach (var p in procs)
            {
                sb.AppendLine($"{idx++}. <code>{HtmlEncode(p.Name)}</code> — CPU {p.CpuPercent:F1}% | RAM {p.MemoryMb:F0} MB");
            }
        }
        return sb.ToString();
    }

    private static object[][] BuildTopProcessesKeyboard() =>
    [
        [
            new { text = "🔄 Refresh", callback_data = "top_refresh" },
            new { text = "📊 Back to Status", callback_data = "status" }
        ],
        [
            new { text = "🏠 Menu", callback_data = "menu" }
        ]
    ];

    private static async Task<string> BuildMediaTextAsync()
    {
        var np = await MediaSessionService.GetNowPlayingAsync();
        if (!np.HasSession)
            return "🎵 <b>Media Player</b>\nNo active media session detected.";

        string state = np.IsPlaying ? "▶️ Playing" : "⏸ Paused";
        return $"🎵 <b>Media Player</b> ({state})\n" +
               $"<b>Title:</b> {HtmlEncode(np.Title)}\n" +
               (string.IsNullOrWhiteSpace(np.Artist) ? "" : $"<b>Artist:</b> {HtmlEncode(np.Artist)}\n") +
               (string.IsNullOrWhiteSpace(np.Album) ? "" : $"<b>Album:</b> {HtmlEncode(np.Album)}\n");
    }

    private static object[][] BuildMediaKeyboard() =>
    [
        [
            new { text = "⏮ Prev", callback_data = "media_prev" },
            new { text = "⏯ Play/Pause", callback_data = "media_playpause" },
            new { text = "⏭ Next", callback_data = "media_next" }
        ],
        [
            new { text = "🔄 Refresh", callback_data = "media_refresh" },
            new { text = "🏠 Menu", callback_data = "menu" }
        ]
    ];

    private static string BuildAudioBrightnessText()
    {
        var (vol, muted) = AudioService.GetVolumeState();
        int? bright = BrightnessService.GetBrightnessPercent();
        return $"🔊 <b>Audio & Display</b>\n" +
               $"• <b>Volume:</b> {vol}% {(muted ? "(🔇 Muted)" : "")}\n" +
               $"• <b>Brightness:</b> {(bright is not null ? $"{bright}%" : "N/A (Desktop/External)")}";
    }

    private static object[][] BuildAudioBrightnessKeyboard() =>
    [
        [
            new { text = "🔉 -10%", callback_data = "vol_down" },
            new { text = "🔇 Mute", callback_data = "vol_mute" },
            new { text = "🔊 +10%", callback_data = "vol_up" }
        ],
        [
            new { text = "🔅 Bright -10%", callback_data = "br_down" },
            new { text = "🔆 Bright +10%", callback_data = "br_up" }
        ],
        [
            new { text = "🏠 Menu", callback_data = "menu" }
        ]
    ];

    private static string BuildOpenAppsText()
    {
        var windows = WindowTracker.GetRunningWindows();
        var sb = new StringBuilder();
        sb.AppendLine($"🪟 <b>Open Applications ({windows.Count})</b>");
        foreach (var w in windows.Take(15))
        {
            string title = w.Title.Length > 45 ? w.Title[..42] + "..." : w.Title;
            sb.AppendLine($"• <code>{HtmlEncode(w.ProcessName)}</code> — {HtmlEncode(title)}");
        }
        sb.AppendLine("\nTip: Send <code>/kill &lt;process_name&gt;</code> to close an app.");
        return sb.ToString();
    }

    private static object[][] BuildOpenAppsKeyboard() =>
    [
        [
            new { text = "🔄 Refresh", callback_data = "apps" },
            new { text = "🏠 Menu", callback_data = "menu" }
        ]
    ];

    private static object[][] BuildPowerKeyboard() =>
    [
        [
            new { text = "🔒 Lock", callback_data = "pwr_lock" },
            new { text = "🖥️ Screen Off", callback_data = "pwr_screenoff" }
        ],
        [
            new { text = "🌙 Sleep", callback_data = "pwr_sleep" },
            new { text = "🔄 Restart", callback_data = "pwr_restart" }
        ],
        [
            new { text = "⏻ Shutdown", callback_data = "pwr_shutdown" },
            new { text = "⏰ Shutdown 30m", callback_data = "pwr_shutdown_30" }
        ],
        [
            new { text = "❌ Cancel Shutdown", callback_data = "pwr_cancel_shutdown" },
            new { text = "🏠 Menu", callback_data = "menu" }
        ]
    ];

    private static async Task SendScreenshotAsync(string token, long chatId)
    {
        try
        {
            var bounds = SystemInformation.VirtualScreen;
            using var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
            }

            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Jpeg);
            ms.Position = 0;

            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(chatId.ToString()), "chat_id");
            form.Add(new StringContent($"📷 {Environment.MachineName} — {DateTime.Now:HH:mm:ss}"), "caption");
            form.Add(new StringContent(JsonSerializer.Serialize(new { inline_keyboard = BuildScreenshotKeyboard() })), "reply_markup");

            var fileContent = new ByteArrayContent(ms.ToArray());
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(fileContent, "photo", "screenshot.jpg");

            using var resp = await Http.PostAsync($"https://api.telegram.org/bot{token}/sendPhoto", form);
            if (!resp.IsSuccessStatusCode)
            {
                string err = await resp.Content.ReadAsStringAsync();
                LogService.Warn("Telegram", $"sendPhoto failed: {err}");
            }
        }
        catch (Exception ex)
        {
            await SendMessageAsync(token, chatId, $"❌ Failed to capture screenshot: {HtmlEncode(ex.Message)}");
        }
    }

    private static object[][] BuildScreenshotKeyboard() =>
    [
        [
            new { text = "🔄 Retake", callback_data = "ss" },
            new { text = "🏠 Menu", callback_data = "menu" }
        ]
    ];

    private static async Task RegisterBotCommandsAsync(string token, CancellationToken ct)
    {
        try
        {
            var payload = new
            {
                commands = new[]
                {
                    new { command = "menu", description = "Open remote dashboard" },
                    new { command = "status", description = "CPU, RAM, battery, network" },
                    new { command = "top", description = "Top processes by CPU" },
                    new { command = "screenshot", description = "Capture screen" },
                    new { command = "media", description = "Media player controls" },
                    new { command = "vol", description = "Volume & screen brightness" },
                    new { command = "apps", description = "List open applications" },
                    new { command = "lock", description = "Lock Windows" },
                    new { command = "screenoff", description = "Turn off monitor" },
                    new { command = "sleep", description = "Sleep laptop" },
                    new { command = "restart", description = "Restart laptop" },
                    new { command = "shutdown", description = "Shut down (optional minutes)" },
                    new { command = "cancelshutdown", description = "Cancel scheduled shutdown" }
                }
            };
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            await Http.PostAsync($"https://api.telegram.org/bot{token}/setMyCommands", content, ct);
        }
        catch
        {
            // Ignore command registration errors
        }
    }

    private static async Task SendMessageAsync(string token, long chatId, string htmlText, object[][]? inlineKeyboard = null)
    {
        object payload = inlineKeyboard is not null
            ? new
            {
                chat_id = chatId,
                text = htmlText,
                parse_mode = "HTML",
                reply_markup = new { inline_keyboard = inlineKeyboard }
            }
            : new
            {
                chat_id = chatId,
                text = htmlText,
                parse_mode = "HTML"
            };

        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var resp = await Http.PostAsync($"https://api.telegram.org/bot{token}/sendMessage", content);
        resp.EnsureSuccessStatusCode();
    }

    private static async Task EditMessageAsync(string token, long chatId, int messageId, string htmlText, object[][]? inlineKeyboard = null)
    {
        object payload = inlineKeyboard is not null
            ? new
            {
                chat_id = chatId,
                message_id = messageId,
                text = htmlText,
                parse_mode = "HTML",
                reply_markup = new { inline_keyboard = inlineKeyboard }
            }
            : new
            {
                chat_id = chatId,
                message_id = messageId,
                text = htmlText,
                parse_mode = "HTML"
            };

        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        await Http.PostAsync($"https://api.telegram.org/bot{token}/editMessageText", content);
    }

    private static async Task AnswerCallbackQueryAsync(string token, string callbackQueryId, string? text = null, bool showAlert = false)
    {
        try
        {
            var payload = new
            {
                callback_query_id = callbackQueryId,
                text = text ?? string.Empty,
                show_alert = showAlert
            };
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            await Http.PostAsync($"https://api.telegram.org/bot{token}/answerCallbackQuery", content);
        }
        catch
        {
            // Ignore callback ack errors
        }
    }

    private static string HtmlEncode(string? input)
        => WebUtility.HtmlEncode(input ?? string.Empty);
}
