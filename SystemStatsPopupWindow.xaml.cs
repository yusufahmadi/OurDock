using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using OurDock.Models;
using OurDock.Services;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class SystemStatsPopupWindow : Window
{
    private readonly SystemStatusService _statusService;
    private readonly DispatcherTimer _refreshTimer;
    private bool _isClosing;
    private Brush _primaryBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
    private Brush _secondaryBrush = new SolidColorBrush(Color.FromRgb(0x8C, 0x94, 0xA6));
    private Brush _trackBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));

    public SystemStatsPopupWindow(TopBarTheme theme, SystemStatusService sharedService)
    {
        InitializeComponent();
        _statusService = sharedService;
        ApplyTheme(theme);

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        _refreshTimer.Tick += async (_, _) => await RefreshAsync();
        Loaded += async (_, _) =>
        {
            await RefreshAsync();
            _refreshTimer.Start();
        };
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

        _primaryBrush = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        _secondaryBrush = new SolidColorBrush(isLight ? Color.FromRgb(0x52, 0x5A, 0x6B) : Color.FromRgb(0x8C, 0x94, 0xA6));
        _trackBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x20, 0x00, 0x00, 0x00) : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        var cardBg = new SolidColorBrush(isLight ? Color.FromArgb(0x10, 0x00, 0x00, 0x00) : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));

        HeaderText.Foreground = _primaryBrush;
        TaskMgrBtn.Foreground = _primaryBrush;
        CpuTitleText.Foreground = _primaryBrush;
        CpuPctText.Foreground = _primaryBrush;
        CpuSubText.Foreground = _secondaryBrush;
        RamTitleText.Foreground = _primaryBrush;
        RamPctText.Foreground = _primaryBrush;
        RamSubText.Foreground = _secondaryBrush;
        GpuTitleText.Foreground = _primaryBrush;
        GpuNameText.Foreground = _secondaryBrush;
        DiskTitleText.Foreground = _primaryBrush;
        DiskActiveText.Foreground = _secondaryBrush;
        NetTitleText.Foreground = _primaryBrush;
        NetLabelText.Foreground = _secondaryBrush;

        CpuCard.Background = cardBg;
        RamCard.Background = cardBg;
        GpuCard.Background = cardBg;
        DiskCard.Background = cardBg;
        NetCard.Background = cardBg;
        GpuTrack.Background = _trackBrush;
    }

    private async Task RefreshAsync()
    {
        var snap = await Task.Run(_statusService.SampleDetailed);
        if (_isClosing) return;

        // CPU
        var cpuCol = new SolidColorBrush(SystemStatusService.GetUsageColor(snap.CpuPercent));
        CpuArc.Stroke = cpuCol;
        CpuArc.Data = SystemStatusService.BuildDonutArcGeometry(42, 4.5, snap.CpuPercent);
        CpuPctText.Text = $"{snap.CpuPercent}%";
        CpuSubText.Text = snap.CpuName;
        CpuSubText.ToolTip = snap.CpuName;

        // RAM
        var ramCol = new SolidColorBrush(SystemStatusService.GetUsageColor(snap.RamPercent));
        RamArc.Stroke = ramCol;
        RamArc.Data = SystemStatusService.BuildDonutArcGeometry(42, 4.5, snap.RamPercent);
        RamPctText.Text = $"{snap.RamPercent}%";
        RamSubText.Text = $"{snap.RamUsedGb:0.0} / {snap.RamTotalGb:0.0} GB";

        // GPU
        int gpuPct = snap.GpuPercent ?? 0;
        var gpuCol = new SolidColorBrush(SystemStatusService.GetUsageColor(gpuPct));
        GpuNameText.Text = snap.GpuName;
        GpuPctText.Text = snap.GpuPercent.HasValue ? $"{gpuPct}%" : "N/A";
        GpuPctText.Foreground = snap.GpuPercent.HasValue ? gpuCol : _secondaryBrush;
        GpuFill.Background = gpuCol;
        double gpuTrackW = GpuTrack.ActualWidth > 0 ? GpuTrack.ActualWidth : 266.0;
        GpuFill.Width = snap.GpuPercent.HasValue ? gpuTrackW * Math.Clamp(gpuPct, 0, 100) / 100.0 : 0;

        // Disk
        DiskActiveText.Text = snap.DiskActivePercent.HasValue
            ? $"Active {snap.DiskActivePercent.Value}%"
            : "Storage";
        DrivesPanel.Children.Clear();
        for (int i = 0; i < snap.Drives.Count; i++)
        {
            var d = snap.Drives[i];
            var driveColor = new SolidColorBrush(SystemStatusService.GetUsageColor(d.UsedPercent));
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, i == snap.Drives.Count - 1 ? 0 : 6) };

            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
            var spaceText = new TextBlock
            {
                Text = $"{d.UsedGb:0} / {d.TotalGb:0} GB ({d.UsedPercent}%)",
                FontSize = 10.5,
                Foreground = _secondaryBrush,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right
            };
            DockPanel.SetDock(spaceText, Dock.Right);
            header.Children.Add(spaceText);
            header.Children.Add(new TextBlock
            {
                Text = d.Name,
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = _primaryBrush
            });
            row.Children.Add(header);

            double trackW = 266.0;
            var track = new Border
            {
                Height = 4,
                CornerRadius = new CornerRadius(2),
                Background = _trackBrush,
                ClipToBounds = true,
                Child = new Border
                {
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    Width = trackW * Math.Clamp(d.UsedPercent, 0, 100) / 100.0,
                    CornerRadius = new CornerRadius(2),
                    Background = driveColor
                }
            };
            row.Children.Add(track);
            DrivesPanel.Children.Add(row);
        }

        // Network
        NetLabelText.Text = snap.NetworkLabel;
        NetDownText.Text = snap.NetworkConnected ? $"↓ {snap.NetworkDownSpeed}" : "Offline";
        NetUpText.Text = snap.NetworkConnected ? $"↑ {snap.NetworkUpSpeed}" : string.Empty;
    }

    public void ShowBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight)
    {
        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = DesiredSize.Width > 0 ? DesiredSize.Width : 316;

        var screenPt = anchor.PointToScreen(new System.Windows.Point(anchor.ActualWidth / 2.0, anchor.ActualHeight));
        double anchorCenterX = screenPt.X * dpiX;
        double sbLeft = screen.Bounds.Left * dpiX;
        double sbRight = screen.Bounds.Right * dpiX;
        double sbTop = screen.Bounds.Top * dpiY;

        Left = Math.Clamp(anchorCenterX - w / 2.0, sbLeft + 8, sbRight - w - 8);
        Top = sbTop + topBarHeight + 6;
        Show();
        Activate();
    }

    private void TaskMgr_Click(object sender, RoutedEventArgs e)
    {
        NetworkStatusService.OpenTaskManager();
        CloseSafely();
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
        _refreshTimer.Stop();
        base.OnClosing(e);
    }

    private void CloseSafely()
    {
        if (_isClosing) return;
        _isClosing = true;
        _refreshTimer.Stop();
        try { Close(); } catch (InvalidOperationException) { }
    }
}
