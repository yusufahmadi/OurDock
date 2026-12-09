using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using OurDock.Models;
using OurDock.Native;
using OurDock.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class UserProfilePopupWindow : Window
{
    private bool _isClosing;
    private IntPtr _targetWindowHwnd;

    public event Action? PreferencesRequested;

    public UserProfilePopupWindow(TopBarTheme theme)
    {
        InitializeComponent();
        _targetWindowHwnd = WindowTilingService.GetEligibleForegroundWindow();
        ApplyTheme(theme);
        LoadProfile();
    }

    private void ApplyTheme(TopBarTheme theme)
    {
        bool isLight = theme == TopBarTheme.Light;
        PopupRoot.Background = isLight
            ? new SolidColorBrush(Color.FromArgb(0xF5, 0xF4, 0xF6, 0xFA))
            : new SolidColorBrush(Color.FromArgb(0xF2, 0x19, 0x1C, 0x24));
        PopupRoot.BorderBrush = isLight
            ? new SolidColorBrush(Color.FromArgb(0x28, 0x00, 0x00, 0x00))
            : new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

        var cardBg = new SolidColorBrush(isLight ? Color.FromRgb(0xE8, 0xEC, 0xF4) : Color.FromRgb(0x23, 0x27, 0x33));
        var tileHoverBg = new SolidColorBrush(isLight ? Color.FromRgb(0xDC, 0xE2, 0xEE) : Color.FromRgb(0x2D, 0x32, 0x42));
        Brush primary = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        Brush secondary = new SolidColorBrush(isLight ? Color.FromRgb(0x4A, 0x51, 0x62) : Color.FromRgb(0x9A, 0xA2, 0xB2));

        foreach (Border tile in new[] { ProfileCard, TaskMgrTile, WinSettingsTile, PreferencesTile, ShowDesktopTile })
        {
            tile.Background = cardBg;
            tile.MouseEnter += (_, _) => tile.Background = tileHoverBg;
            tile.MouseLeave += (_, _) => tile.Background = cardBg;
        }

        SystemToolsCard.Background = cardBg;
        WindowTilingCard.Background = cardBg;
        PowerCard.Background = cardBg;
        PowerDivider.Background = new SolidColorBrush(isLight
            ? Color.FromArgb(0x20, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));

        DisplayNameText.Foreground = primary;
        AccountMetaText.Foreground = secondary;
        AccountChevronText.Foreground = secondary;
        LockHintText.Foreground = secondary;
        SystemToolsHeaderText.Foreground = primary;
        SystemToolsArrowText.Foreground = secondary;
        WindowTilingHeaderText.Foreground = secondary;

        foreach (TextBlock t in new[] { TaskMgrTitle, WinSettingsTitle, PreferencesTitle, ShowDesktopTitle })
            t.Foreground = primary;
        foreach (TextBlock s in new[] { TaskMgrSub, WinSettingsSub, PreferencesSub, ShowDesktopSub })
            s.Foreground = secondary;

        foreach (UIElement child in SystemToolsGrid.Children)
        {
            if (child is Button toolBtn)
                toolBtn.Foreground = primary;
        }

        foreach (Button b in new[] { TileLeftBtn, TileRightBtn, TileCenterBtn, TileMaxBtn })
            b.Foreground = primary;

        foreach (Button b in new[] { LockBtn, SignOutBtn, SleepBtn, RestartBtn })
            b.Foreground = primary;

        ShutDownBtn.Foreground = new SolidColorBrush(isLight
            ? Color.FromRgb(0xD9, 0x2D, 0x20)
            : Color.FromRgb(0xFF, 0x6B, 0x6B));
    }

    private void LoadProfile()
    {
        var profile = UserProfileService.GetProfile();
        DisplayNameText.Text = profile.DisplayName;
        AccountMetaText.Text = $"{profile.AccountName}  •  {profile.MachineName}";
        AccountRoleText.Text = profile.RoleLabel;
        AvatarInitialText.Text = profile.Initial;

        if (profile.Avatar is not null)
        {
            AvatarImage.Source = profile.Avatar;
            AvatarImage.Visibility = Visibility.Visible;
            AvatarInitialText.Visibility = Visibility.Collapsed;
        }
        else
        {
            AvatarImage.Visibility = Visibility.Collapsed;
            AvatarInitialText.Visibility = Visibility.Visible;
        }
    }

    public void ShowBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight)
    {
        Opacity = 0;
        Left = -10000;
        Top = -10000;
        Show();
        UpdateLayout();

        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        var anchorPt = anchor.PointToScreen(new System.Windows.Point(anchor.ActualWidth / 2.0, anchor.ActualHeight));
        double anchorCenterX = anchorPt.X * dpiX;

        double sbLeft = screen.Bounds.Left * dpiX;
        double sbTop = screen.Bounds.Top * dpiY;
        double sbRight = screen.Bounds.Right * dpiX;

        double left = anchorCenterX - (ActualWidth / 2.0);
        if (left + ActualWidth > sbRight - 8) left = sbRight - ActualWidth - 8;
        if (left < sbLeft + 8) left = sbLeft + 8;

        Left = left;
        Top = sbTop + topBarHeight + 6;
        Opacity = 1;

        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.SetForegroundWindow(hwnd);
        Activate();
    }

    private void AccountSettings_Click(object sender, MouseButtonEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenSettingsUri("ms-settings:yourinfo");
    }

    private void TaskManager_Click(object sender, MouseButtonEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenTaskManager();
    }

    private void WindowsSettings_Click(object sender, MouseButtonEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.OpenSettingsUri("ms-settings:");
    }

    private void Preferences_Click(object sender, MouseButtonEventArgs e)
    {
        CloseSafely();
        PreferencesRequested?.Invoke();
    }

    private void ShowDesktop_Click(object sender, MouseButtonEventArgs e)
    {
        CloseSafely();
        NetworkStatusService.ShowDesktop();
    }

    private void TileLeft_Click(object sender, RoutedEventArgs e) => SnapAndClose(WindowSnapLayout.LeftHalf);
    private void TileRight_Click(object sender, RoutedEventArgs e) => SnapAndClose(WindowSnapLayout.RightHalf);
    private void TileCenter_Click(object sender, RoutedEventArgs e) => SnapAndClose(WindowSnapLayout.CenterLarge);
    private void TileMax_Click(object sender, RoutedEventArgs e) => SnapAndClose(WindowSnapLayout.Maximize);

    private void SnapAndClose(WindowSnapLayout layout)
    {
        IntPtr target = _targetWindowHwnd;
        CloseSafely();
        if (target != IntPtr.Zero)
            WindowTilingService.SnapWindow(target, layout);
    }

    private void ToggleSystemTools_Click(object sender, RoutedEventArgs e)
    {
        bool expand = SystemToolsGrid.Visibility != Visibility.Visible;
        SystemToolsGrid.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
        SystemToolsArrowText.Text = expand ? "▴" : "▾";
        UpdateLayout();
    }

    private void SystemTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tool }) return;
        CloseSafely();

        switch (tool)
        {
            case "terminal":
                NetworkStatusService.OpenTerminal(asAdmin: false);
                break;
            case "terminal_admin":
                NetworkStatusService.OpenTerminal(asAdmin: true);
                break;
            case "run":
                NetworkStatusService.OpenRunDialog();
                break;
            case "installed_apps":
                NetworkStatusService.OpenSettingsUri("ms-settings:appsfeatures");
                break;
            case "devmgmt":
                NetworkStatusService.OpenShell("devmgmt.msc");
                break;
            case "diskmgmt":
                NetworkStatusService.OpenShell("diskmgmt.msc");
                break;
            case "network":
                NetworkStatusService.OpenShell("ncpa.cpl");
                break;
            case "compmgmt":
                NetworkStatusService.OpenShell("compmgmt.msc");
                break;
            case "eventvwr":
                NetworkStatusService.OpenShell("eventvwr.msc");
                break;
            case "power_options":
                NetworkStatusService.OpenSettingsUri("ms-settings:powersleep");
                break;
            case "system_info":
                NetworkStatusService.OpenSettingsUri("ms-settings:about");
                break;
            case "mobility":
                NetworkStatusService.OpenShell("mblctr.exe");
                break;
        }
    }

    private void LockScreen_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        PowerService.LockScreen();
    }

    private void SignOut_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        PowerService.SignOut();
    }

    private void Sleep_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        PowerService.Sleep();
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        PowerService.RestartWindows();
    }

    private void ShutDown_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        PowerService.ShutDownWindows();
    }

    private void Window_Deactivated(object? sender, EventArgs e) => CloseSafely();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            CloseSafely();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _isClosing = true;
        base.OnClosing(e);
    }

    private void CloseSafely()
    {
        if (_isClosing) return;
        _isClosing = true;
        try { Close(); } catch (InvalidOperationException) { }
    }
}
