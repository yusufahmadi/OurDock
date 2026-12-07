using System.IO;

namespace OurDock.Services;

public static class ShortcutResolver
{
    public static (string TargetPath, string Arguments, string Name) Resolve(string filePath)
    {
        if (!string.Equals(Path.GetExtension(filePath), ".lnk", StringComparison.OrdinalIgnoreCase))
        {
            return (filePath, string.Empty, AppNameHelper.GetFriendlyName(filePath));
        }

        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is not null)
            {
                dynamic? shell = Activator.CreateInstance(shellType);
                if (shell is not null)
                {
                    dynamic shortcut = shell.CreateShortcut(filePath);
                    string target = shortcut.TargetPath ?? string.Empty;
                    string args = shortcut.Arguments ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(target) && File.Exists(target))
                    {
                        return (target, args, Path.GetFileNameWithoutExtension(filePath));
                    }
                }
            }
        }
        catch
        {
            // Fallback to the .lnk path itself
        }

        return (filePath, string.Empty, Path.GetFileNameWithoutExtension(filePath));
    }
}
