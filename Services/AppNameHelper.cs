using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;

namespace OurDock.Services;

public static class AppNameHelper
{
    private static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string GetFriendlyName(string? exePath, string? fallback = null)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return fallback ?? string.Empty;

        if (Cache.TryGetValue(exePath, out var cached))
            return cached;

        string result = string.Empty;
        try
        {
            if (File.Exists(exePath))
            {
                var info = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrWhiteSpace(info.FileDescription))
                {
                    result = info.FileDescription.Trim();
                }
                else if (!string.IsNullOrWhiteSpace(info.ProductName))
                {
                    result = info.ProductName.Trim();
                }
            }
        }
        catch
        {
            // Ignore unreadable file metadata
        }

        if (string.IsNullOrWhiteSpace(result))
        {
            result = !string.IsNullOrWhiteSpace(fallback)
                ? fallback
                : Path.GetFileNameWithoutExtension(exePath);
        }

        Cache[exePath] = result;
        return result;
    }
}
