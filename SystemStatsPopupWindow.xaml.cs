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
    private readonly Queue<double> _netHistory = new();
    private bool _isClosing;
    private bool _sortProcByCpu;
    private static readonly SolidColorBrush BrushGreen = Freeze(Color.FromRgb(0x34, 0xD3, 0x99));
    private static readonly SolidColorBrush BrushYellow = Freeze(Color.FromRgb(0xFA, 0xCC, 0x15));
    private static readonly SolidColorBrush BrushRed = Freeze(Color.FromRgb(0xF8, 0x71, 0x71));

    private static SolidColorBrush Freeze(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static SolidColorBrush GetUsageBrush(int percent) => percent switch
    {
        >= 80 => BrushRed,
        >= 50 => BrushYellow,
        _ => BrushGreen
    };

    private Brush _primaryBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
    private Brush _secondaryBrush = new SolidColorBrush(Color.FromRgb(0x8C, 0x94, 0xA6));
    private Brush _tabInactiveBrush = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));

    public bool IsPinned { get; private set; }
    private bool _isRefreshing;

    public SystemStatsPopupWindow(TopBarTheme theme, SystemStatusService sharedService)
    {
        InitializeComponent();
        _statusService = sharedService;
        ApplyTheme(theme);
        UpdateProcTabsVisual();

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
        _tabInactiveBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x14, 0x00, 0x00, 0x00) : Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
        var cardBg = new SolidColorBrush(isLight ? Color.FromArgb(0x10, 0x00, 0x00, 0x00) : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));

        HeaderText.Foreground = _primaryBrush;
        TaskMgrBtn.Foreground = _primaryBrush;
        CpuTitleText.Foreground = _primaryBrush;
        CpuPctText.Foreground = _primaryBrush;
        CpuSubText.Foreground = _secondaryBrush;
        GpuTitleText.Foreground = _primaryBrush;
        GpuPctText.Foreground = _primaryBrush;
        GpuNameText.Foreground = _secondaryBrush;
        RamTitleText.Foreground = _primaryBrush;
        RamPctText.Foreground = _primaryBrush;
        RamSubText.Foreground = _secondaryBrush;
        DiskTitleText.Foreground = _primaryBrush;
        DiskPctText.Foreground = _primaryBrush;
        DiskSubText.Foreground = _secondaryBrush;
        NetTitleText.Foreground = _primaryBrush;
        NetLabelText.Foreground = _secondaryBrush;
        PowerTitleText.Foreground = _secondaryBrush;
        BatteryPctText.Foreground = _primaryBrush;
        BatterySubText.Foreground = _secondaryBrush;
        PingTitleText.Foreground = _secondaryBrush;
        PingMsText.Foreground = _primaryBrush;
        PingHostText.Foreground = _secondaryBrush;
        ProcessesTitleText.Foreground = _secondaryBrush;

        CpuCard.Background = cardBg;
        GpuCard.Background = cardBg;
        RamCard.Background = cardBg;
        DiskCard.Background = cardBg;
        NetCard.Background = cardBg;
        PowerCard.Background = cardBg;
        PingCard.Background = cardBg;
        ProcessesCard.Background = cardBg;
        PinBtn.Background = _tabInactiveBrush;
        PinIconPath.Fill = _primaryBrush;
    }

    private async Task RefreshAsync()
    {
        if (_isRefreshing) return;
        _isRefreshing = true;
        DetailedSystemSnapshot snap;
        List<SystemStatusService.TopProcessEntry> procs;
        int? pingMs;
        BatteryDetailSnapshot bat;
        try
        {
            var snapTask = Task.Run(_statusService.SampleDetailed);
            var procTask = Task.Run(() => SystemStatusService.GetTopProcesses(_sortProcByCpu, 6));
            var pingTask = SystemStatusService.PingAsync();
            var batTask = Task.Run(() => PowerService.GetBatteryDetail(forceRefreshPlans: false));

            await Task.WhenAll(snapTask, procTask, pingTask, batTask);
            if (_isClosing) return;

            snap = snapTask.Result;
            procs = procTask.Result;
            pingMs = pingTask.Result;
            bat = batTask.Result;
        }
        finally
        {
            _isRefreshing = false;
        }

        // CPU
        CpuArc.Stroke = GetUsageBrush(snap.CpuPercent);
        CpuArc.Data = SystemStatusService.BuildDonutArcGeometry(40, 4.0, snap.CpuPercent);
        CpuPctText.Text = $"{snap.CpuPercent}%";
        CpuSubText.Text = $"{Environment.ProcessorCount}T • {ShortenCpuName(snap.CpuName)}";
        CpuSubText.ToolTip = snap.CpuName;

        // GPU
        int gpuPct = snap.GpuPercent ?? 0;
        GpuArc.Stroke = snap.GpuPercent.HasValue ? GetUsageBrush(gpuPct) : _secondaryBrush;
        GpuArc.Data = SystemStatusService.BuildDonutArcGeometry(40, 4.0, gpuPct);
        GpuPctText.Text = snap.GpuPercent.HasValue ? $"{gpuPct}%" : "N/A";
        GpuNameText.Text = ShortenGpuName(snap.GpuName);
        GpuNameText.ToolTip = snap.GpuName;

        // RAM
        RamArc.Stroke = GetUsageBrush(snap.RamPercent);
        RamArc.Data = SystemStatusService.BuildDonutArcGeometry(40, 4.0, snap.RamPercent);
        RamPctText.Text = $"{snap.RamPercent}%";
        RamSubText.Text = $"{snap.RamUsedGb:0.0}/{snap.RamTotalGb:0.0} GB";

        // Primary Disk
        var primaryDrive = snap.Drives.FirstOrDefault();
        if (primaryDrive is not null)
        {
            DiskArc.Stroke = GetUsageBrush(primaryDrive.UsedPercent);
            DiskArc.Data = SystemStatusService.BuildDonutArcGeometry(40, 4.0, primaryDrive.UsedPercent);
            DiskPctText.Text = $"{primaryDrive.UsedPercent}%";
            DiskTitleText.Text = $"Disk {primaryDrive.Name.TrimEnd('\\')}";
            DiskSubText.Text = $"{primaryDrive.UsedGb:0}/{primaryDrive.TotalGb:0} GB";
        }

        // Network + Sparkline
        NetLabelText.Text = snap.NetworkLabel;
        NetDownText.Text = snap.NetworkConnected ? $"↓ {snap.NetworkDownSpeed}" : "Offline";
        NetUpText.Text = snap.NetworkConnected ? $"↑ {snap.NetworkUpSpeed}" : string.Empty;
        UpdateSparkline(ParseSpeedKb(snap.NetworkDownSpeed));

        // Battery / Power
        if (bat.Percent >= 0)
        {
            BatteryPctText.Text = $"{bat.Percent}%";
            BatteryPctText.Foreground = bat.IsCharging
                ? new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99))
                : bat.Percent <= 20
                    ? new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71))
                    : _primaryBrush;
            if (bat.IsCharging)
                BatterySubText.Text = bat.Percent >= 100 ? "Plugged in" : "Charging";
            else if (bat.RemainingSeconds > 0)
            {
                var ts = TimeSpan.FromSeconds(bat.RemainingSeconds);
                BatterySubText.Text = ts.TotalHours >= 1 ? $"{(int)ts.TotalHours}h {ts.Minutes}m left" : $"{ts.Minutes}m left";
            }
            else
                BatterySubText.Text = "On battery";
        }
        else
        {
            BatteryPctText.Text = "AC";
            BatterySubText.Text = "Plugged in";
        }

        // Ping
        if (pingMs.HasValue)
        {
            PingMsText.Text = $"{pingMs.Value} ms";
            PingMsText.Foreground = new SolidColorBrush(pingMs.Value switch
            {
                <= 40 => Color.FromRgb(0x34, 0xD3, 0x99),
                <= 100 => Color.FromRgb(0xFB, 0xBF, 0x24),
                _ => Color.FromRgb(0xF8, 0x71, 0x71)
            });
        }
        else
        {
            PingMsText.Text = "Timeout";
            PingMsText.Foreground = _secondaryBrush;
        }

        // Top Processes
        RenderProcesses(procs);
    }

    private void UpdateSparkline(double currentKb)
    {
        _netHistory.Enqueue(currentKb);
        while (_netHistory.Count > 24)
            _netHistory.Dequeue();

        double w = NetSparkCanvas.ActualWidth > 0 ? NetSparkCanvas.ActualWidth : 184.0;
        double h = 32.0;
        double max = Math.Max(64.0, _netHistory.Max());
        var pts = new PointCollection();
        var arr = _netHistory.ToArray();
        for (int i = 0; i < arr.Length; i++)
        {
            double x = arr.Length == 1 ? w : (i / 23.0) * w;
            double y = h - Math.Clamp(arr[i] / max, 0.0, 1.0) * (h - 6) - 2;
            pts.Add(new System.Windows.Point(x, y));
        }
        NetSparkline.Points = pts;
    }

    private static double ParseSpeedKb(string speedText)
    {
        if (string.IsNullOrWhiteSpace(speedText)) return 0;
        var parts = speedText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !double.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out double val))
            return 0;
        return parts[1].StartsWith("MB", StringComparison.OrdinalIgnoreCase) ? val * 1024.0 : val;
    }

    private void RenderProcesses(List<SystemStatusService.TopProcessEntry> procs)
    {
        ProcessesPanel.Children.Clear();
        foreach (var p in procs)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            string metric = _sortProcByCpu
                ? $"{p.CpuPercent}%"
                : (p.MemoryMb >= 1024 ? $"{p.MemoryMb / 1024.0:0.1}G" : $"{p.MemoryMb:0}M");

            var valText = new TextBlock
            {
                Text = metric,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _primaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(valText, Dock.Right);
            dp.Children.Add(valText);

            dp.Children.Add(new TextBlock
            {
                Text = p.Name,
                FontSize = 11,
                Foreground = _secondaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });

            ProcessesPanel.Children.Add(dp);
        }
    }

    private void UpdateProcTabsVisual()
    {
        ProcCpuTab.Background = _sortProcByCpu ? AccentService.PrimaryBrush : _tabInactiveBrush;
        ProcCpuTabText.Foreground = _sortProcByCpu ? System.Windows.Media.Brushes.White : _secondaryBrush;
        ProcMemTab.Background = !_sortProcByCpu ? AccentService.PrimaryBrush : _tabInactiveBrush;
        ProcMemTabText.Foreground = !_sortProcByCpu ? System.Windows.Media.Brushes.White : _secondaryBrush;
    }

    private async void ProcCpuTab_Click(object sender, MouseButtonEventArgs e)
    {
        _sortProcByCpu = true;
        UpdateProcTabsVisual();
        await RefreshAsync();
    }

    private async void ProcMemTab_Click(object sender, MouseButtonEventArgs e)
    {
        _sortProcByCpu = false;
        UpdateProcTabsVisual();
        await RefreshAsync();
    }

    private void PinBtn_Click(object sender, MouseButtonEventArgs e)
    {
        IsPinned = !IsPinned;
        PinBtn.Background = IsPinned ? AccentService.PrimaryBrush : _tabInactiveBrush;
        PinIconPath.Fill = IsPinned ? System.Windows.Media.Brushes.White : _primaryBrush;
        PinIconPath.Opacity = IsPinned ? 1.0 : 0.8;
    }

    private static string ShortenCpuName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Processor";
        string s = raw.Replace("Intel(R) Core(TM) ", "", StringComparison.OrdinalIgnoreCase)
                      .Replace("Intel(R) ", "", StringComparison.OrdinalIgnoreCase)
                      .Replace("AMD ", "", StringComparison.OrdinalIgnoreCase)
                      .Replace(" Processor", "", StringComparison.OrdinalIgnoreCase)
                      .Replace(" CPU", "", StringComparison.OrdinalIgnoreCase)
                      .Replace("(R)", "", StringComparison.OrdinalIgnoreCase)
                      .Replace("(TM)", "", StringComparison.OrdinalIgnoreCase);
        int atIdx = s.IndexOf('@');
        if (atIdx > 0) s = s[..atIdx];
        return s.Trim();
    }

    private static string ShortenGpuName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Graphics";
        return raw.Replace("NVIDIA GeForce ", "", StringComparison.OrdinalIgnoreCase)
                  .Replace("AMD Radeon(TM) ", "", StringComparison.OrdinalIgnoreCase)
                  .Replace("Intel(R) ", "", StringComparison.OrdinalIgnoreCase)
                  .Replace(" Laptop GPU", "", StringComparison.OrdinalIgnoreCase)
                  .Trim();
    }

    public void ShowBelowAnchor(FrameworkElement anchor, Screen screen, double topBarHeight)
    {
        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = DesiredSize.Width > 0 ? DesiredSize.Width : 444;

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

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (!IsPinned)
            CloseSafely();
    }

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
