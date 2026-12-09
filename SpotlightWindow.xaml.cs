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
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class SpotlightWindow : Window
{
    private readonly DockConfig _config;
    private readonly Action _openPreferences;
    private readonly Action _restartDock;
    private bool _isClosing;

    public Brush PrimaryBrush { get; private set; } = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA));
    public Brush SecondaryBrush { get; private set; } = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB2));

    public SpotlightWindow(DockConfig config, Action openPreferences, Action restartDock)
    {
        _config = config;
        _openPreferences = openPreferences;
        _restartDock = restartDock;

        InitializeComponent();
        DataContext = this;
        ApplyTheme(config.TopBarTheme);

        _ = Task.Run(LauncherService.WarmUpCache);
    }

    private void ApplyTheme(TopBarTheme theme)
    {
        bool isLight = theme == TopBarTheme.Light;
        RootBorder.Background = isLight
            ? new SolidColorBrush(Color.FromArgb(0xF7, 0xF4, 0xF6, 0xFA))
            : new SolidColorBrush(Color.FromArgb(0xF5, 0x18, 0x1B, 0x22));
        RootBorder.BorderBrush = isLight
            ? new SolidColorBrush(Color.FromArgb(0x28, 0x00, 0x00, 0x00))
            : new SolidColorBrush(Color.FromArgb(0x3C, 0xFF, 0xFF, 0xFF));

        PrimaryBrush = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        SecondaryBrush = new SolidColorBrush(isLight ? Color.FromRgb(0x4A, 0x51, 0x62) : Color.FromRgb(0x9A, 0xA2, 0xB2));

        QueryBox.Foreground = PrimaryBrush;
        ResultsDivider.Background = new SolidColorBrush(isLight
            ? Color.FromArgb(0x1E, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
    }

    public void ShowCenteredOnActiveScreen()
    {
        var screen = WindowTracker.GetActiveScreen();
        var source = PresentationSource.FromVisual(System.Windows.Application.Current.MainWindow);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        double left = screen.Bounds.Left * dpiX + ((screen.Bounds.Width * dpiX) - Width) / 2.0;
        double top = screen.Bounds.Top * dpiY + (screen.Bounds.Height * dpiY) * 0.22;

        Left = left;
        Top = top;

        Show();
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.SetForegroundWindow(hwnd);
        Activate();
        QueryBox.Focus();
        RefreshResults();
    }

    private void QueryBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        PlaceholderText.Visibility = string.IsNullOrEmpty(QueryBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        RefreshResults();
    }

    private void RefreshResults()
    {
        var items = LauncherService.Search(QueryBox.Text, _config.PinnedApps, _openPreferences, _restartDock);
        ResultsList.ItemsSource = items;

        bool hasItems = items.Count > 0;
        ResultsDivider.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
        ResultsList.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
        if (hasItems)
            ResultsList.SelectedIndex = 0;
    }

    private void LaunchSelected()
    {
        if (ResultsList.SelectedItem is not LauncherEntry entry) return;
        CloseSafely();
        LauncherService.Execute(entry);
    }

    private void ResultsList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => LaunchSelected();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CloseSafely();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            LaunchSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = Math.Min(ResultsList.Items.Count - 1, ResultsList.SelectedIndex + 1);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = Math.Max(0, ResultsList.SelectedIndex - 1);
            e.Handled = true;
        }
    }

    private void Window_Deactivated(object? sender, EventArgs e) => CloseSafely();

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
