using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using OurDock.Models;
using OurDock.Services;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OurDock;

public partial class ModernDialogWindow : Window
{
    public MessageBoxResult Result { get; private set; } = MessageBoxResult.Cancel;

    private ModernDialogWindow(
        string title,
        string message,
        string primaryText,
        string? secondaryText,
        string? cancelText,
        bool isDestructive,
        string glyph)
    {
        InitializeComponent();

        var cfg = ConfigManager.Load();
        if (cfg.PopupsMatchSkin)
            DockSkinService.ApplyPopupSkin(this, cfg);

        TitleText.Text = title;
        MessageText.Text = message;
        IconGlyph.Text = glyph;

        if (isDestructive)
        {
            var red = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
            IconBadge.Background = new SolidColorBrush(Color.FromArgb(0x28, 0xEF, 0x44, 0x44));
            IconGlyph.Foreground = red;
            PrimaryBtn.Background = red;
        }
        else
        {
            IconBadge.Background = new SolidColorBrush(Color.FromArgb(0x28,
                AccentService.PrimaryColor.R, AccentService.PrimaryColor.G, AccentService.PrimaryColor.B));
            IconGlyph.Foreground = AccentService.PrimaryBrush;
            PrimaryBtn.Background = AccentService.PrimaryBrush;
        }

        PrimaryBtn.Content = primaryText;

        if (string.IsNullOrWhiteSpace(secondaryText))
            SecondaryBtn.Visibility = Visibility.Collapsed;
        else
        {
            SecondaryBtn.Content = secondaryText;
            SecondaryBtn.Visibility = Visibility.Visible;
        }

        if (string.IsNullOrWhiteSpace(cancelText))
            CancelBtn.Visibility = Visibility.Collapsed;
        else
        {
            CancelBtn.Content = cancelText;
            CancelBtn.Visibility = Visibility.Visible;
        }

        Loaded += (_, _) =>
        {
            PositionOnActiveScreen();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            DialogScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            DialogScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            Activate();
        };
    }

    private void PositionOnActiveScreen()
    {
        var screen = WallpaperService.GetScreenAtCursor();
        var src = PresentationSource.FromVisual(this);
        double dpiX = src?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = src?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        double sbLeft = screen.Bounds.Left * dpiX;
        double sbTop = screen.Bounds.Top * dpiY;
        double sbW = screen.Bounds.Width * dpiX;
        double sbH = screen.Bounds.Height * dpiY;

        Left = sbLeft + (sbW - ActualWidth) / 2.0;
        Top = sbTop + (sbH - ActualHeight) / 2.0;
    }

    public static bool Confirm(
        string title,
        string message,
        string confirmText = "Confirm",
        string cancelText = "Cancel",
        bool isDestructive = false,
        string glyph = "\uE7E8",
        Window? owner = null)
    {
        var dlg = new ModernDialogWindow(title, message, confirmText, null, cancelText, isDestructive, glyph);
        if (owner is { IsLoaded: true })
            dlg.Owner = owner;
        dlg.ShowDialog();
        return dlg.Result == MessageBoxResult.Yes;
    }

    public static void Alert(
        string title,
        string message,
        string okText = "OK",
        string glyph = "\uE946",
        Window? owner = null)
    {
        var dlg = new ModernDialogWindow(title, message, okText, null, null, false, glyph);
        if (owner is { IsLoaded: true })
            dlg.Owner = owner;
        dlg.ShowDialog();
    }

    public static MessageBoxResult AskThreeWay(
        string title,
        string message,
        string primaryText,
        string secondaryText,
        string cancelText = "Cancel",
        string glyph = "\uE897",
        Window? owner = null)
    {
        var dlg = new ModernDialogWindow(title, message, primaryText, secondaryText, cancelText, false, glyph);
        if (owner is { IsLoaded: true })
            dlg.Owner = owner;
        dlg.ShowDialog();
        return dlg.Result;
    }

    private void PrimaryBtn_Click(object sender, RoutedEventArgs e)
    {
        Result = MessageBoxResult.Yes;
        Close();
    }

    private void SecondaryBtn_Click(object sender, RoutedEventArgs e)
    {
        Result = MessageBoxResult.No;
        Close();
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e)
    {
        Result = MessageBoxResult.Cancel;
        Close();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Result = MessageBoxResult.Cancel;
            Close();
        }
        else if (e.Key == Key.Enter)
        {
            Result = MessageBoxResult.Yes;
            Close();
        }
    }
}
