using System.IO;
using System.Security.Principal;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using OurDock.Native;

namespace OurDock.Services;

public sealed record UserProfileInfo(
    string DisplayName,
    string AccountName,
    string MachineName,
    string RoleLabel,
    string Initial,
    ImageSource? Avatar);

public static class UserProfileService
{
    private const int NameDisplay = 3;

    public static UserProfileInfo GetProfile()
    {
        string accountName = Environment.UserName;
        string machineName = Environment.MachineName;
        string displayName = GetDisplayName(accountName);
        string roleLabel = GetRoleLabel();
        string initial = string.IsNullOrWhiteSpace(displayName)
            ? "U"
            : displayName.Trim()[0].ToString().ToUpperInvariant();
        ImageSource? avatar = LoadAccountPicture();

        return new UserProfileInfo(displayName, accountName, machineName, roleLabel, initial, avatar);
    }

    private static string GetDisplayName(string fallback)
    {
        try
        {
            uint size = 256;
            var sb = new StringBuilder((int)size);
            if (Win32.GetUserNameEx(NameDisplay, sb, ref size))
            {
                var name = sb.ToString().Trim();
                if (!string.IsNullOrWhiteSpace(name))
                    return name;
            }
        }
        catch
        {
            // Fallback to Environment.UserName
        }

        return string.IsNullOrWhiteSpace(fallback) ? "User" : fallback;
    }

    private static string GetRoleLabel()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator)
                ? "Administrator"
                : "Standard User";
        }
        catch
        {
            return "Local Account";
        }
    }

    private static ImageSource? LoadAccountPicture()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            string? sid = identity.User?.Value;
            if (string.IsNullOrWhiteSpace(sid)) return null;

            using var key = Registry.LocalMachine.OpenSubKey(
                $@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\{sid}");
            if (key is null) return null;

            foreach (string valueName in new[] { "Image192", "Image96", "Image448", "Image40" })
            {
                if (key.GetValue(valueName) is string path &&
                    !string.IsNullOrWhiteSpace(path) &&
                    File.Exists(path))
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(path, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
        }
        catch
        {
            // Fallback to circular initial avatar
        }

        return null;
    }
}
