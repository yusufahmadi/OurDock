using System.Diagnostics;
using System.IO;
using System.Text;

namespace OurDock.Services;

public enum LogLevel
{
    Debug,
    Info,
    Warn,
    Error
}

public static class LogService
{
    private const long MaxLogBytes = 2 * 1024 * 1024; // 2 MB
    private const int RetentionDays = 7;
    private static readonly object Sync = new();
    private static int _sessionErrorCount;
    private static int _sessionWarningCount;
    private static string _lastCleanupDate = string.Empty;

    public static string LogFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OurDock",
        "logs");

    public static string LogFilePath => GetDailyLogFilePath(DateTime.Now);
    public static string LegacyLogFilePath { get; } = Path.Combine(LogFolder, "ourdock.log");
    public static string PrevLogFilePath { get; } = Path.Combine(LogFolder, "ourdock.prev.log");

    private static string GetDailyLogFilePath(DateTime date)
        => Path.Combine(LogFolder, $"ourdock-{date:yyyy-MM-dd}.log");

    public static bool VerboseEnabled { get; set; }

    public static event Action? LogWritten;

    public static (int Errors, int Warnings) GetSessionCounts()
    {
        lock (Sync)
            return (_sessionErrorCount, _sessionWarningCount);
    }

    public static void Debug(string source, string message)
    {
        if (!VerboseEnabled) return;
        Write(LogLevel.Debug, source, message, null);
    }

    public static void Info(string source, string message)
        => Write(LogLevel.Info, source, message, null);

    public static void Warn(string source, string message, Exception? ex = null)
        => Write(LogLevel.Warn, source, message, ex);

    public static void Error(string source, string message, Exception? ex = null)
        => Write(LogLevel.Error, source, message, ex);

    private static void Write(LogLevel level, string source, string message, Exception? ex)
    {
        try
        {
            string tag = level switch
            {
                LogLevel.Debug => "DEBUG",
                LogLevel.Info => "INFO",
                LogLevel.Warn => "WARN",
                _ => "ERROR"
            };

            var sb = new StringBuilder();
            sb.Append('[')
              .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
              .Append("] [")
              .Append(tag)
              .Append("] [")
              .Append(source)
              .Append("] ")
              .Append(message);

            if (ex is not null)
            {
                sb.Append(" | ")
                  .Append(ex.GetType().Name)
                  .Append(": ")
                  .Append(ex.Message.Replace('\r', ' ').Replace('\n', ' '));

                if (!string.IsNullOrWhiteSpace(ex.StackTrace))
                {
                    sb.AppendLine();
                    sb.Append(ex.StackTrace);
                }
            }

            string entry = sb.ToString();

            lock (Sync)
            {
                if (level == LogLevel.Error) _sessionErrorCount++;
                else if (level == LogLevel.Warn) _sessionWarningCount++;

                Directory.CreateDirectory(LogFolder);
                string todayFile = LogFilePath;
                CleanupOldLogsIfNeeded();
                RotateIfNeeded(todayFile);
                File.AppendAllText(todayFile, entry + Environment.NewLine, Encoding.UTF8);
            }

            LogWritten?.Invoke();
        }
        catch
        {
            // Never let logging throw back into caller
        }
    }

    private static void CleanupOldLogsIfNeeded()
    {
        try
        {
            string todayKey = DateTime.Now.ToString("yyyy-MM-dd");
            if (_lastCleanupDate == todayKey) return;
            _lastCleanupDate = todayKey;

            DateTime cutoff = DateTime.Now.Date.AddDays(-(RetentionDays - 1));
            foreach (string file in Directory.EnumerateFiles(LogFolder, "ourdock-*.log"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (name.Length >= 18 && DateTime.TryParseExact(
                    name.Substring(8, 10),
                    "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None,
                    out var fileDate))
                {
                    if (fileDate < cutoff)
                        File.Delete(file);
                }
            }
        }
        catch
        {
            // Ignore retention cleanup errors
        }
    }

    private static void RotateIfNeeded(string logFilePath)
    {
        try
        {
            if (!File.Exists(logFilePath)) return;
            var fi = new FileInfo(logFilePath);
            if (fi.Length < MaxLogBytes) return;

            if (File.Exists(PrevLogFilePath))
                File.Delete(PrevLogFilePath);
            File.Move(logFilePath, PrevLogFilePath);
        }
        catch
        {
            // Ignore rotation errors
        }
    }

    public static List<string> ReadLines(int maxLines = 400)
    {
        lock (Sync)
        {
            try
            {
                if (!Directory.Exists(LogFolder))
                    return [];

                var files = new List<string>();
                if (File.Exists(LegacyLogFilePath))
                    files.Add(LegacyLogFilePath);

                files.AddRange(Directory.EnumerateFiles(LogFolder, "ourdock-*.log")
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase));

                if (files.Count == 0)
                    return [];

                var allLines = new List<string>();
                foreach (string file in files)
                {
                    try
                    {
                        allLines.AddRange(File.ReadAllLines(file, Encoding.UTF8));
                    }
                    catch
                    {
                        // Skip unreadable file
                    }
                }

                if (allLines.Count <= maxLines)
                    return allLines;

                return allLines.Skip(allLines.Count - maxLines).ToList();
            }
            catch
            {
                return [];
            }
        }
    }

    public static void ClearLogs()
    {
        lock (Sync)
        {
            try
            {
                if (Directory.Exists(LogFolder))
                {
                    foreach (string file in Directory.EnumerateFiles(LogFolder, "ourdock*.log"))
                        File.Delete(file);
                }
                _sessionErrorCount = 0;
                _sessionWarningCount = 0;
            }
            catch
            {
                // Ignore clear errors
            }
        }
        LogWritten?.Invoke();
    }

    public static void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(LogFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", LogFolder) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell errors
        }
    }
}
