using System.Diagnostics;
using System.IO;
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
using Image = System.Windows.Controls.Image;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class FolderStackPopupWindow : Window
{
    private readonly string _folderPath;
    private readonly List<FileSystemInfo> _allEntries = [];
    private bool _isClosing;

    public FolderStackPopupWindow(string folderPath, string title, DockSkin skin)
    {
        InitializeComponent();
        _folderPath = folderPath;
        FolderTitleText.Text = string.IsNullOrWhiteSpace(title) ? Path.GetFileName(folderPath) : title;

        ApplyTheme(DockSkinService.IsLightSkin(skin));
        PopulateEntries();
    }

    private void ApplyTheme(bool isLight)
    {
        PopupRoot.Background = isLight
            ? new SolidColorBrush(Color.FromArgb(0xF5, 0xF4, 0xF6, 0xFA))
            : new SolidColorBrush(Color.FromArgb(0xF2, 0x19, 0x1C, 0x24));
        PopupRoot.BorderBrush = isLight
            ? new SolidColorBrush(Color.FromArgb(0x28, 0x00, 0x00, 0x00))
            : new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

        Brush primary = new SolidColorBrush(isLight ? Color.FromRgb(0x18, 0x1A, 0x20) : Color.FromRgb(0xF4, 0xF6, 0xFA));
        Brush secondary = new SolidColorBrush(isLight ? Color.FromRgb(0x52, 0x5A, 0x6A) : Color.FromRgb(0x9A, 0xA2, 0xB2));

        FolderTitleText.Foreground = primary;
        EmptyStateText.Foreground = secondary;
        HeaderDivider.Background = new SolidColorBrush(isLight
            ? Color.FromArgb(0x20, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));

        OpenExplorerBtn.Background = new SolidColorBrush(isLight ? Color.FromRgb(0xE3, 0xE7, 0xEF) : Color.FromRgb(0x26, 0x2A, 0x36));
        OpenExplorerBtn.BorderBrush = new SolidColorBrush(isLight ? Color.FromRgb(0xCC, 0xD2, 0xDF) : Color.FromRgb(0x3A, 0x40, 0x50));
        OpenExplorerBtn.Foreground = primary;

        SearchBorder.Background = new SolidColorBrush(isLight ? Color.FromArgb(0x14, 0x00, 0x00, 0x00) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
        SearchBorder.BorderBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x20, 0x00, 0x00, 0x00) : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
        SearchBox.Foreground = primary;
        SearchBox.CaretBrush = primary;
        SearchPlaceholder.Foreground = secondary;
    }

    private void PopulateEntries()
    {
        _allEntries.Clear();
        ItemsListPanel.Children.Clear();
        if (!Directory.Exists(_folderPath))
        {
            EmptyStateText.Text = "Folder not found.";
            EmptyStateText.Visibility = Visibility.Visible;
            SearchBorder.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            var dirInfo = new DirectoryInfo(_folderPath);
            var entries = dirInfo.EnumerateFileSystemInfos()
                .Where(e => (e.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                .OrderByDescending(e => e is DirectoryInfo)
                .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .Take(200)
                .ToList();

            _allEntries.AddRange(entries);
            SearchBorder.Visibility = _allEntries.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            RenderEntries(string.Empty);
        }
        catch
        {
            EmptyStateText.Text = "Unable to read folder.";
            EmptyStateText.Visibility = Visibility.Visible;
            SearchBorder.Visibility = Visibility.Collapsed;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string q = SearchBox.Text;
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(q) ? Visibility.Visible : Visibility.Collapsed;
        RenderEntries(q.Trim());
    }

    private void RenderEntries(string filter)
    {
        ItemsListPanel.Children.Clear();

        if (_allEntries.Count == 0)
        {
            EmptyStateText.Text = "This folder is empty.";
            EmptyStateText.Visibility = Visibility.Visible;
            return;
        }

        var filtered = string.IsNullOrEmpty(filter)
            ? _allEntries
            : _allEntries.Where(e => e.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

        if (filtered.Count == 0)
        {
            EmptyStateText.Text = "No matching items.";
            EmptyStateText.Visibility = Visibility.Visible;
            return;
        }

        EmptyStateText.Visibility = Visibility.Collapsed;
        foreach (var entry in filtered)
        {
            var row = new DockPanel();
                var iconSource = IconHelper.GetIconForPath(entry.FullName);
                var img = new Image
                {
                    Source = iconSource,
                    Width = 20,
                    Height = 20,
                    Margin = new Thickness(0, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                DockPanel.SetDock(img, Dock.Left);
                row.Children.Add(img);

                if (entry is DirectoryInfo)
                {
                    var arrow = new TextBlock
                    {
                        Text = "›",
                        FontSize = 14,
                        Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x96, 0xA6)),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(6, 0, 2, 0)
                    };
                    DockPanel.SetDock(arrow, Dock.Right);
                    row.Children.Add(arrow);
                }

                row.Children.Add(new TextBlock
                {
                    Text = entry.Name,
                    Foreground = FolderTitleText.Foreground,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

                string targetPath = entry.FullName;
                var btn = new Button
                {
                    Style = (Style)FindResource("StackRowButtonStyle"),
                    Content = row,
                    ToolTip = targetPath
                };
                btn.Click += (_, _) =>
                {
                    CloseSafely();
                    OpenTarget(targetPath);
                };
                ItemsListPanel.Children.Add(btn);
            }
    }

    public void ShowNearAnchor(FrameworkElement anchor, Screen screen, DockPosition position)
    {
        Opacity = 0;
        Left = -10000;
        Top = -10000;
        Show();
        UpdateLayout();

        var source = PresentationSource.FromVisual(anchor);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        var topLeft = anchor.PointToScreen(new System.Windows.Point(0, 0));
        double ax = topLeft.X * dpiX;
        double ay = topLeft.Y * dpiY;
        double aw = anchor.ActualWidth;
        double ah = anchor.ActualHeight;

        double sbLeft = screen.Bounds.Left * dpiX;
        double sbTop = screen.Bounds.Top * dpiY;
        double sbRight = screen.Bounds.Right * dpiX;
        double sbBottom = screen.Bounds.Bottom * dpiY;

        double left;
        double top;

        switch (position)
        {
            case DockPosition.Top:
                left = ax + (aw - ActualWidth) / 2.0;
                top = ay + ah + 10;
                break;
            case DockPosition.Left:
                left = ax + aw + 10;
                top = ay + (ah - ActualHeight) / 2.0;
                break;
            case DockPosition.Right:
                left = ax - ActualWidth - 10;
                top = ay + (ah - ActualHeight) / 2.0;
                break;
            case DockPosition.Bottom:
            default:
                left = ax + (aw - ActualWidth) / 2.0;
                top = ay - ActualHeight - 10;
                break;
        }

        if (left + ActualWidth > sbRight - 8) left = sbRight - ActualWidth - 8;
        if (left < sbLeft + 8) left = sbLeft + 8;
        if (top + ActualHeight > sbBottom - 8) top = sbBottom - ActualHeight - 8;
        if (top < sbTop + 8) top = sbTop + 8;

        Left = left;
        Top = top;
        Opacity = 1;

        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.SetForegroundWindow(hwnd);
        Activate();
    }

    private void OpenExplorer_Click(object sender, RoutedEventArgs e)
    {
        CloseSafely();
        OpenTarget(_folderPath);
    }

    private static void OpenTarget(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore shell launch errors
        }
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
