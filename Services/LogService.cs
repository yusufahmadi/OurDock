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
    private static readonly object Sync = new();
    private static int _sessionErrorCount;
    private static int _sessionWarningCount;

    public static string LogFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OurDock",
        "logs");

    public static string LogFilePath { get; } = Path.Combine(LogFolder, "ourdock.log");
    public static string PrevLogFilePath { get; } = Path.Combine(LogFolder, "ourdock.prev.log");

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
                RotateIfNeeded();
                File.AppendAllText(LogFilePath, entry + Environment.NewLine, Encoding.UTF8);
            }

            LogWritten?.Invoke();
        }
        catch
        {
            // Never let logging throw back into caller
        }
    }

    private static void RotateIfNeeded()
    {
        try
        {
            if (!File.Exists(LogFilePath)) return;
            var fi = new FileInfo(LogFilePath);
            if (fi.Length < MaxLogBytes) return;

            if (File.Exists(PrevLogFilePath))
                File.Delete(PrevLogFilePath);
            File.Move(LogFilePath, PrevLogFilePath);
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
                if (!File.Exists(LogFilePath))
                    return [];

                var lines = File.ReadAllLines(LogFilePath, Encoding.UTF8);
                if (lines.Length <= maxLines)
                    return [.. lines];

                return lines.Skip(lines.Length - maxLines).ToList();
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
                if (File.Exists(LogFilePath))
                    File.Delete(LogFilePath);
                if (File.Exists(PrevLogFilePath))
                    File.Delete(PrevLogFilePath);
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
