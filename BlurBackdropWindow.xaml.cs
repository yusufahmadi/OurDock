using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using OurDock.Models;
using OurDock.Native;

namespace OurDock;

public partial class BlurBackdropWindow : Window
{
    private IntPtr _hwnd;
    private BackdropStyle _currentStyle = BackdropStyle.Acrylic;

    public BlurBackdropWindow()
    {
        InitializeComponent();
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;

        if (HwndSource.FromHwnd(_hwnd) is { CompositionTarget: not null } source)
        {
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
        }

        int exStyle = Win32.GetWindowLong(_hwnd, Win32.GWL_EXSTYLE);
        Win32.SetWindowLong(
            _hwnd,
            Win32.GWL_EXSTYLE,
            exStyle | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TRANSPARENT);

        var margins = new Win32.MARGINS
        {
            cxLeftWidth = -1,
            cxRightWidth = -1,
            cyTopHeight = -1,
            cyBottomHeight = -1
        };
        Win32.DwmExtendFrameIntoClientArea(_hwnd, ref margins);

        int darkMode = 1;
        Win32.DwmSetWindowAttribute(_hwnd, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

        int cornerPref = Win32.DWMWCP_ROUND;
        Win32.DwmSetWindowAttribute(_hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

        ApplyBackdrop(_currentStyle);
    }

    public static bool UsesBlurWindow(BackdropStyle style) =>
        style is not BackdropStyle.SolidGlass and not BackdropStyle.None;

    public void ApplyBackdrop(BackdropStyle style)
    {
        _currentStyle = style;
        if (_hwnd == IntPtr.Zero) return;

        switch (style)
        {
            case BackdropStyle.ClassicBlur:
                SetDwmBackdrop(Win32.DWMSBT_NONE);
                SetCompositionAccent(Win32.ACCENT_ENABLE_BLURBEHIND, 0);
                break;
            case BackdropStyle.CustomAcrylic:
                SetDwmBackdrop(Win32.DWMSBT_NONE);
                SetCompositionAccent(Win32.ACCENT_ENABLE_ACRYLICBLURBEHIND, 0x01000000);
                break;
            case BackdropStyle.Acrylic:
                SetCompositionAccent(Win32.ACCENT_DISABLED, 0);
                SetDwmBackdrop(Win32.DWMSBT_TRANSIENTWINDOW);
                break;
            case BackdropStyle.Mica:
                SetCompositionAccent(Win32.ACCENT_DISABLED, 0);
                SetDwmBackdrop(Win32.DWMSBT_MAINWINDOW);
                break;
            case BackdropStyle.MicaAlt:
                SetCompositionAccent(Win32.ACCENT_DISABLED, 0);
                SetDwmBackdrop(Win32.DWMSBT_TABBEDWINDOW);
                break;
            default:
                SetCompositionAccent(Win32.ACCENT_DISABLED, 0);
                SetDwmBackdrop(Win32.DWMSBT_NONE);
                break;
        }
    }

    private void SetDwmBackdrop(int backdrop)
    {
        Win32.DwmSetWindowAttribute(_hwnd, Win32.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
    }

    private void SetCompositionAccent(int accentState, uint gradientColor)
    {
        var accent = new Win32.ACCENT_POLICY
        {
            AccentState = accentState,
            AccentFlags = accentState == Win32.ACCENT_DISABLED ? 0 : 2,
            GradientColor = gradientColor,
            AnimationId = 0
        };
        int size = System.Runtime.InteropServices.Marshal.SizeOf(accent);
        IntPtr ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(size);
        try
        {
            System.Runtime.InteropServices.Marshal.StructureToPtr(accent, ptr, false);
            var data = new Win32.WINDOWCOMPOSITIONATTRIBDATA
            {
                Attribute = Win32.WCA_ACCENT_POLICY,
                Data = ptr,
                SizeOfData = size
            };
            Win32.SetWindowCompositionAttribute(_hwnd, ref data);
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);
        }
    }

    public void SyncToPill(FrameworkElement pill, IntPtr mainDockHwnd, double cornerRadiusDip)
    {
        if (!UsesBlurWindow(_currentStyle) ||
            !pill.IsVisible ||
            pill.ActualWidth <= 0 ||
            pill.ActualHeight <= 0)
        {
            if (IsVisible) Hide();
            return;
        }

        if (!IsVisible)
        {
            Left = -10000;
            Top = -10000;
            Show();
        }

        if (_hwnd == IntPtr.Zero)
            _hwnd = new WindowInteropHelper(this).Handle;

        var source = PresentationSource.FromVisual(pill);
        if (source?.CompositionTarget is null) return;

        var toDevice = source.CompositionTarget.TransformToDevice;
        var topLeft = pill.PointToScreen(new System.Windows.Point(0, 0));
        var devSize = toDevice.Transform(new System.Windows.Point(pill.ActualWidth, pill.ActualHeight));
        var devRadius = toDevice.Transform(new System.Windows.Point(cornerRadiusDip, cornerRadiusDip));

        int x = (int)Math.Round(topLeft.X);
        int y = (int)Math.Round(topLeft.Y);
        int w = Math.Max(1, (int)Math.Round(devSize.X));
        int h = Math.Max(1, (int)Math.Round(devSize.Y));
        int ellipse = Math.Max(4, (int)Math.Round(devRadius.X * 2));

        // Position directly behind MainWindow in Z-order
        Win32.SetWindowPos(
            _hwnd,
            mainDockHwnd,
            x,
            y,
            w,
            h,
            Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);

        // Match DockPill's exact rounded rectangle
        IntPtr rgn = Win32.CreateRoundRectRgn(0, 0, w + 1, h + 1, ellipse, ellipse);
        Win32.SetWindowRgn(_hwnd, rgn, true);
    }

    public void SyncToElements(
        Window ownerWindow,
        IntPtr ownerHwnd,
        IReadOnlyList<(FrameworkElement Element, double CornerRadiusDip)> elements)
    {
        if (!UsesBlurWindow(_currentStyle) ||
            !ownerWindow.IsVisible ||
            ownerHwnd == IntPtr.Zero)
        {
            if (IsVisible) Hide();
            return;
        }

        var source = PresentationSource.FromVisual(ownerWindow);
        if (source?.CompositionTarget is null)
        {
            if (IsVisible) Hide();
            return;
        }

        var toDevice = source.CompositionTarget.TransformToDevice;
        var rects = new List<(int X, int Y, int W, int H, int Ellipse)>();

        foreach (var (el, radiusDip) in elements)
        {
            if (!el.IsVisible || el.ActualWidth <= 0 || el.ActualHeight <= 0)
                continue;

            var tl = el.PointToScreen(new System.Windows.Point(0, 0));
            var devSize = toDevice.Transform(new System.Windows.Point(el.ActualWidth, el.ActualHeight));
            var devRadius = toDevice.Transform(new System.Windows.Point(radiusDip, radiusDip));

            int ex = (int)Math.Round(tl.X);
            int ey = (int)Math.Round(tl.Y);
            int ew = Math.Max(1, (int)Math.Round(devSize.X));
            int eh = Math.Max(1, (int)Math.Round(devSize.Y));
            int ell = radiusDip <= 0 ? 0 : Math.Max(4, (int)Math.Round(devRadius.X * 2));
            rects.Add((ex, ey, ew, eh, ell));
        }

        if (rects.Count == 0)
        {
            if (IsVisible) Hide();
            return;
        }

        if (!IsVisible)
        {
            Left = -10000;
            Top = -10000;
            Show();
        }

        if (_hwnd == IntPtr.Zero)
            _hwnd = new WindowInteropHelper(this).Handle;

        int minX = rects.Min(r => r.X);
        int minY = rects.Min(r => r.Y);
        int maxX = rects.Max(r => r.X + r.W);
        int maxY = rects.Max(r => r.Y + r.H);
        int totalW = Math.Max(1, maxX - minX);
        int totalH = Math.Max(1, maxY - minY);

        Win32.SetWindowPos(
            _hwnd,
            ownerHwnd,
            minX,
            minY,
            totalW,
            totalH,
            Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);

        IntPtr combined = Win32.CreateRectRgn(0, 0, 0, 0);
        foreach (var r in rects)
        {
            int rx = r.X - minX;
            int ry = r.Y - minY;
            IntPtr part = r.Ellipse <= 0
                ? Win32.CreateRectRgn(rx, ry, rx + r.W, ry + r.H)
                : Win32.CreateRoundRectRgn(rx, ry, rx + r.W + 1, ry + r.H + 1, r.Ellipse, r.Ellipse);
            Win32.CombineRgn(combined, combined, part, Win32.RGN_OR);
            Win32.DeleteObject(part);
        }
        Win32.SetWindowRgn(_hwnd, combined, true);
    }
}
