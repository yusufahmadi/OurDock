using System.Windows;
using System.Windows.Media;
using OurDock.Models;
using Color = System.Windows.Media.Color;

namespace OurDock.Services;

public static class AccentService
{
    private static AccentColor _current = AccentColor.Blue;
    private static SolidColorBrush _primaryBrush = CreateFrozen(GetColors(AccentColor.Blue).Primary);
    private static SolidColorBrush _glowBrush = CreateFrozen(GetColors(AccentColor.Blue).Glow);

    public static AccentColor Current => _current;
    public static Color PrimaryColor => GetColors(_current).Primary;
    public static Color GlowColor => GetColors(_current).Glow;
    public static SolidColorBrush PrimaryBrush => _primaryBrush;
    public static SolidColorBrush GlowBrush => _glowBrush;

    public static (Color Primary, Color Glow) GetColors(AccentColor accent) => accent switch
    {
        AccentColor.Purple => (Color.FromRgb(0x8B, 0x5C, 0xF6), Color.FromRgb(0xC4, 0xA8, 0xFF)),
        AccentColor.Emerald => (Color.FromRgb(0x10, 0xB9, 0x81), Color.FromRgb(0x6E, 0xE7, 0xB7)),
        AccentColor.Cyan => (Color.FromRgb(0x06, 0xB6, 0xD4), Color.FromRgb(0x67, 0xE8, 0xF9)),
        AccentColor.Rose => (Color.FromRgb(0xF4, 0x3F, 0x5E), Color.FromRgb(0xFD, 0xA4, 0xAF)),
        AccentColor.Amber => (Color.FromRgb(0xF5, 0x9E, 0x0B), Color.FromRgb(0xFC, 0xD3, 0x4D)),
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
        if (changed)
        {
            _primaryBrush = CreateFrozen(primary);
            _glowBrush = CreateFrozen(glow);
        }

        if (System.Windows.Application.Current is not { } app)
            return;

        if (!changed && app.Resources["AccentColor"] is Color existing && existing == primary)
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
