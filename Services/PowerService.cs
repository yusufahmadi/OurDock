using System.Diagnostics;
using System.Windows;
using OurDock.Native;

namespace OurDock.Services;

public static class PowerService
{
    public static void LockScreen()
    {
        try
        {
            Win32.LockWorkStation();
        }
        catch
        {
            // Ignore lock errors
        }
    }

    public static void Sleep()
    {
        try
        {
            System.Windows.Forms.Application.SetSuspendState(
                System.Windows.Forms.PowerState.Suspend,
                force: false,
                disableWakeEvent: false);
        }
        catch
        {
            // Ignore sleep errors
        }
    }

    public static void SignOut()
    {
        var result = System.Windows.MessageBox.Show(
            "Are you sure you want to sign out of Windows now?",
            "Sign Out",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (result == MessageBoxResult.Yes)
            RunShutdown("/l");
    }

    public static void RestartWindows()
    {
        var result = System.Windows.MessageBox.Show(
            "Are you sure you want to restart your computer now?",
            "Restart Computer",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (result == MessageBoxResult.Yes)
            RunShutdown("/r /t 0");
    }

    public static void ShutDownWindows()
    {
        var result = System.Windows.MessageBox.Show(
            "Are you sure you want to shut down your computer now?",
            "Shut Down",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (result == MessageBoxResult.Yes)
            RunShutdown("/s /t 0");
    }

    private static void RunShutdown(string args)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch
        {
            // Ignore shell launch errors
        }
    }
}
