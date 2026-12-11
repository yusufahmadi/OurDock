using System.Windows;
using System.Windows.Media;
using OurDock.Models;
using Color = System.Windows.Media.Color;

namespace OurDock.Services;

public static class AccentService
{
    private static AccentColor _current = AccentColor.Blue;
    private static Color _primaryColor = GetColors(AccentColor.Blue).Primary;
    private static Color _glowColor = GetColors(AccentColor.Blue).Glow;
    private static SolidColorBrush _primaryBrush = CreateFrozen(_primaryColor);
    private static SolidColorBrush _glowBrush = CreateFrozen(_glowColor);

    public static AccentColor Current => _current;
    public static Color PrimaryColor => _primaryColor;
    public static Color GlowColor => _glowColor;
    public static SolidColorBrush PrimaryBrush => _primaryBrush;
    public static SolidColorBrush GlowBrush => _glowBrush;

    public static (Color Primary, Color Glow) GetColors(AccentColor accent) => accent switch
    {
        AccentColor.Purple => (Color.FromRgb(0x8B, 0x5C, 0xF6), Color.FromRgb(0xC4, 0xA8, 0xFF)),
        AccentColor.Emerald => (Color.FromRgb(0x10, 0xB9, 0x81), Color.FromRgb(0x6E, 0xE7, 0xB7)),
        AccentColor.Cyan => (Color.FromRgb(0x06, 0xB6, 0xD4), Color.FromRgb(0x67, 0xE8, 0xF9)),
        AccentColor.Rose => (Color.FromRgb(0xF4, 0x3F, 0x5E), Color.FromRgb(0xFD, 0xA4, 0xAF)),
        AccentColor.Amber => (Color.FromRgb(0xF5, 0x9E, 0x0B), Color.FromRgb(0xFC, 0xD3, 0x4D)),
        AccentColor.Indigo => (Color.FromRgb(0x63, 0x66, 0xF1), Color.FromRgb(0xA5, 0xB4, 0xFC)),
        AccentColor.Coral => (Color.FromRgb(0xFF, 0x6B, 0x4A), Color.FromRgb(0xFD, 0xBA, 0x74)),
        AccentColor.Teal => (Color.FromRgb(0x14, 0xB8, 0xA6), Color.FromRgb(0x5E, 0xEA, 0xD4)),
        AccentColor.Yellow => (Color.FromRgb(0xFC, 0xEE, 0x0A), Color.FromRgb(0xFE, 0xF0, 0x8A)),
        AccentColor.Magenta => (Color.FromRgb(0xEC, 0x48, 0x99), Color.FromRgb(0xF9, 0xA8, 0xD4)),
        AccentColor.Blue or _ => (Color.FromRgb(0x0A, 0x84, 0xFF), Color.FromRgb(0x66, 0xD9, 0xFF))
    };

    public static Color GlowWithAlpha(byte alpha)
    {
        var g = GlowColor;
        return Color.FromArgb(alpha, g.R, g.G, g.B);
    }

    public static void Apply(AccentColor accent)
    {
        bool changed = accent != _current;
        _current = accent;

        var (primary, glow) = GetColors(accent);
        ApplyResolvedColors(primary, glow);
    }

    public static void ApplyCustomColor(Color primary)
    {
        byte gr = (byte)Math.Min(255, primary.R + 75);
        byte gg = (byte)Math.Min(255, primary.G + 75);
        byte gb = (byte)Math.Min(255, primary.B + 75);
        ApplyResolvedColors(primary, Color.FromRgb(gr, gg, gb));
    }

    public static void ApplyFromConfig(DockConfig config)
    {
        if (config.TintFromWallpaper && WallpaperService.GetDominantColorFromPrimaryWallpaper() is { } wpColor)
        {
            ApplyCustomColor(wpColor);
            return;
        }
        if (config.AccentColor == AccentColor.Custom &&
            !string.IsNullOrWhiteSpace(config.CustomAccentHex))
        {
            try
            {
                if (System.Windows.Media.ColorConverter.ConvertFromString(config.CustomAccentHex) is Color customColor)
                {
                    ApplyCustomColor(customColor);
                    return;
                }
            }
            catch
            {
                // Fallback to Blue on invalid hex
            }
        }
        Apply(config.AccentColor);
    }

    private static void ApplyResolvedColors(Color primary, Color glow)
    {
        _primaryColor = primary;
        _glowColor = glow;
        _primaryBrush = CreateFrozen(primary);
        _glowBrush = CreateFrozen(glow);

        if (System.Windows.Application.Current is not { } app)
            return;

        app.Resources["AccentColor"] = primary;
        app.Resources["AccentGlowColor"] = glow;
        app.Resources["AccentBrush"] = _primaryBrush;
        app.Resources["AccentGlowBrush"] = _glowBrush;
    }

    private static SolidColorBrush CreateFrozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
