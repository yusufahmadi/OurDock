using OurDock.Models;
using Color = System.Windows.Media.Color;

namespace OurDock.Services;

public sealed record DockSkinPalette(
    Color PillBaseColor,
    Color PillBorderColor,
    Color OuterRimColor,
    Color TileBackgroundColor,
    Color SeparatorColor,
    Color RunningDotColor,
    Color ActiveDotColor);

public static class DockSkinService
{
    public static bool IsLightSkin(DockSkin skin) =>
        skin is DockSkin.LightFrosted or DockSkin.SakuraRose or DockSkin.LightMode or DockSkin.WarmLatte or DockSkin.MintFrost;

    public static void ApplyPopupSkin(System.Windows.Window popup, DockConfig config)
    {
        if (!config.PopupsMatchSkin) return;
        if (popup.FindName("PopupRoot") is not System.Windows.Controls.Border root) return;

        var palette = GetPalette(config.DockSkin);
        byte alpha = (byte)Math.Clamp((int)Math.Round(Math.Clamp(config.DockOpacity, 0.55, 0.96) * 255), 140, 245);
        var bg = Color.FromArgb(alpha, palette.PillBaseColor.R, palette.PillBaseColor.G, palette.PillBaseColor.B);
        var bgBrush = new System.Windows.Media.SolidColorBrush(bg);
        bgBrush.Freeze();
        // Soften border alpha so neon skins (e.g. Cyberpunk) blend calmly with the Top Bar
        byte borderAlpha = (byte)Math.Min((int)palette.PillBorderColor.A, 0x4D);
        var borderColor = Color.FromArgb(borderAlpha, palette.PillBorderColor.R, palette.PillBorderColor.G, palette.PillBorderColor.B);
        var borderBrush = new System.Windows.Media.SolidColorBrush(borderColor);
        borderBrush.Freeze();

        if (popup.FindName("NotchWingPath") is System.Windows.Shapes.Path notchPath &&
            notchPath.Visibility == System.Windows.Visibility.Visible)
        {
            notchPath.Fill = bgBrush;
            if (popup.FindName("NotchWingBorder") is System.Windows.Shapes.Path notchBorder)
                notchBorder.Stroke = borderBrush;
            return;
        }

        root.Background = bgBrush;
        root.BorderBrush = borderBrush;
    }

    public static DockSkinPalette GetPalette(DockSkin skin) => skin switch
    {
        DockSkin.LightFrosted => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0xEE, 0xF2, 0xF7),
            PillBorderColor: Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF),
            OuterRimColor: Color.FromArgb(0x28, 0x00, 0x00, 0x00),
            TileBackgroundColor: Color.FromArgb(0x16, 0x00, 0x00, 0x00),
            SeparatorColor: Color.FromArgb(0x2E, 0x00, 0x00, 0x00),
            RunningDotColor: Color.FromArgb(0x90, 0x18, 0x1A, 0x20),
            ActiveDotColor: Color.FromRgb(0x0A, 0x84, 0xFF)),

        DockSkin.MidnightOLED => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x08, 0x09, 0x0C),
            PillBorderColor: Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF),
            OuterRimColor: Color.FromArgb(0x40, 0x00, 0x00, 0x00),
            TileBackgroundColor: Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF),
            SeparatorColor: Color.FromArgb(0x32, 0xFF, 0xFF, 0xFF),
            RunningDotColor: Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF),
            ActiveDotColor: Color.FromRgb(0x66, 0xD9, 0xFF)),

        DockSkin.OceanBlue => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x10, 0x1D, 0x33),
            PillBorderColor: Color.FromArgb(0x52, 0x64, 0xB5, 0xFF),
            OuterRimColor: Color.FromArgb(0x30, 0x04, 0x0C, 0x1A),
            TileBackgroundColor: Color.FromArgb(0x22, 0x64, 0xB5, 0xFF),
            SeparatorColor: Color.FromArgb(0x42, 0x64, 0xB5, 0xFF),
            RunningDotColor: Color.FromArgb(0xB5, 0xC8, 0xE6, 0xFF),
            ActiveDotColor: Color.FromRgb(0x38, 0xBD, 0xF8)),

        DockSkin.NordFrost => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x24, 0x29, 0x36),
            PillBorderColor: Color.FromArgb(0x4A, 0x88, 0xC0, 0xD0),
            OuterRimColor: Color.FromArgb(0x2C, 0x12, 0x15, 0x1C),
            TileBackgroundColor: Color.FromArgb(0x1E, 0x88, 0xC0, 0xD0),
            SeparatorColor: Color.FromArgb(0x40, 0x88, 0xC0, 0xD0),
            RunningDotColor: Color.FromArgb(0xB8, 0xD8, 0xDE, 0xE9),
            ActiveDotColor: Color.FromRgb(0x88, 0xC0, 0xD0)),

        DockSkin.CyberNeon => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x14, 0x10, 0x24),
            PillBorderColor: Color.FromArgb(0x78, 0xA8, 0x55, 0xF7),
            OuterRimColor: Color.FromArgb(0x36, 0x1F, 0x0A, 0x38),
            TileBackgroundColor: Color.FromArgb(0x24, 0xA8, 0x55, 0xF7),
            SeparatorColor: Color.FromArgb(0x48, 0xC0, 0x84, 0xFC),
            RunningDotColor: Color.FromArgb(0xB8, 0xE9, 0xD5, 0xFF),
            ActiveDotColor: Color.FromRgb(0x22, 0xD3, 0xEE)),

        DockSkin.EmeraldForest => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x0D, 0x20, 0x1A),
            PillBorderColor: Color.FromArgb(0x58, 0x34, 0xD3, 0x99),
            OuterRimColor: Color.FromArgb(0x32, 0x04, 0x12, 0x0C),
            TileBackgroundColor: Color.FromArgb(0x22, 0x10, 0xB9, 0x81),
            SeparatorColor: Color.FromArgb(0x42, 0x34, 0xD3, 0x99),
            RunningDotColor: Color.FromArgb(0xB8, 0xA7, 0xF3, 0xD0),
            ActiveDotColor: Color.FromRgb(0x34, 0xD3, 0x99)),

        DockSkin.SunsetAmber => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x23, 0x15, 0x10),
            PillBorderColor: Color.FromArgb(0x60, 0xFB, 0x92, 0x3C),
            OuterRimColor: Color.FromArgb(0x34, 0x16, 0x0A, 0x05),
            TileBackgroundColor: Color.FromArgb(0x22, 0xF5, 0x9E, 0x0B),
            SeparatorColor: Color.FromArgb(0x44, 0xFB, 0x92, 0x3C),
            RunningDotColor: Color.FromArgb(0xB8, 0xFE, 0xD7, 0xAA),
            ActiveDotColor: Color.FromRgb(0xFB, 0x92, 0x3C)),

        DockSkin.SakuraRose => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0xF9, 0xEB, 0xF0),
            PillBorderColor: Color.FromArgb(0x8A, 0xF4, 0x72, 0xB6),
            OuterRimColor: Color.FromArgb(0x28, 0x83, 0x18, 0x43),
            TileBackgroundColor: Color.FromArgb(0x1C, 0xEC, 0x48, 0x99),
            SeparatorColor: Color.FromArgb(0x36, 0xBE, 0x18, 0x5D),
            RunningDotColor: Color.FromArgb(0xA8, 0x83, 0x18, 0x43),
            ActiveDotColor: Color.FromRgb(0xEC, 0x48, 0x99)),

        DockSkin.CatppuccinMocha => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x1E, 0x1E, 0x2E),
            PillBorderColor: Color.FromArgb(0x58, 0xB4, 0xBE, 0xFE),
            OuterRimColor: Color.FromArgb(0x34, 0x11, 0x11, 0x1B),
            TileBackgroundColor: Color.FromArgb(0x22, 0xCB, 0xA6, 0xF7),
            SeparatorColor: Color.FromArgb(0x42, 0xB4, 0xBE, 0xFE),
            RunningDotColor: Color.FromArgb(0xC0, 0xCD, 0xD6, 0xF4),
            ActiveDotColor: Color.FromRgb(0x89, 0xB4, 0xFA)),

        DockSkin.Dracula => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x28, 0x2A, 0x36),
            PillBorderColor: Color.FromArgb(0x62, 0xBD, 0x93, 0xF9),
            OuterRimColor: Color.FromArgb(0x36, 0x19, 0x1A, 0x21),
            TileBackgroundColor: Color.FromArgb(0x24, 0x62, 0x72, 0xA4),
            SeparatorColor: Color.FromArgb(0x46, 0xFF, 0x79, 0xC6),
            RunningDotColor: Color.FromArgb(0xC0, 0xF8, 0xF8, 0xF2),
            ActiveDotColor: Color.FromRgb(0xFF, 0x79, 0xC6)),

        DockSkin.SolarizedDark => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x00, 0x2B, 0x36),
            PillBorderColor: Color.FromArgb(0x58, 0x2A, 0xA1, 0x98),
            OuterRimColor: Color.FromArgb(0x34, 0x00, 0x1B, 0x22),
            TileBackgroundColor: Color.FromArgb(0x22, 0x2A, 0xA1, 0x98),
            SeparatorColor: Color.FromArgb(0x42, 0x26, 0x8B, 0xD2),
            RunningDotColor: Color.FromArgb(0xB8, 0x93, 0xA1, 0xA1),
            ActiveDotColor: Color.FromRgb(0x2A, 0xA1, 0x98)),

        DockSkin.Transparent => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x15, 0x18, 0x20),
            PillBorderColor: Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF),
            OuterRimColor: Color.FromArgb(0x18, 0x00, 0x00, 0x00),
            TileBackgroundColor: Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF),
            SeparatorColor: Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF),
            RunningDotColor: Color.FromArgb(0xB8, 0xC0, 0xCE, 0xE0),
            ActiveDotColor: Color.FromRgb(0x66, 0xD9, 0xFF)),

        DockSkin.DarkMode => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x11, 0x13, 0x18),
            PillBorderColor: Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF),
            OuterRimColor: Color.FromArgb(0x38, 0x00, 0x00, 0x00),
            TileBackgroundColor: Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF),
            SeparatorColor: Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF),
            RunningDotColor: Color.FromArgb(0xC0, 0xF4, 0xF6, 0xFA),
            ActiveDotColor: Color.FromRgb(0x0A, 0x84, 0xFF)),

        DockSkin.LightMode => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0xF2, 0xF4, 0xF8),
            PillBorderColor: Color.FromArgb(0x30, 0x00, 0x00, 0x00),
            OuterRimColor: Color.FromArgb(0x22, 0x00, 0x00, 0x00),
            TileBackgroundColor: Color.FromArgb(0x14, 0x00, 0x00, 0x00),
            SeparatorColor: Color.FromArgb(0x28, 0x00, 0x00, 0x00),
            RunningDotColor: Color.FromArgb(0x90, 0x18, 0x1A, 0x20),
            ActiveDotColor: Color.FromRgb(0x0A, 0x84, 0xFF)),

        DockSkin.Cyberpunk => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x0E, 0x0B, 0x1A),
            PillBorderColor: Color.FromArgb(0x88, 0xFC, 0xEE, 0x0A),
            OuterRimColor: Color.FromArgb(0x40, 0xFF, 0x2A, 0x85),
            TileBackgroundColor: Color.FromArgb(0x26, 0xFF, 0x2A, 0x85),
            SeparatorColor: Color.FromArgb(0x58, 0x00, 0xF0, 0xFF),
            RunningDotColor: Color.FromArgb(0xCC, 0x00, 0xF0, 0xFF),
            ActiveDotColor: Color.FromRgb(0xFC, 0xEE, 0x0A)),

        DockSkin.TokyoNight => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x1A, 0x1B, 0x26),
            PillBorderColor: Color.FromArgb(0x60, 0x7A, 0xA2, 0xF7),
            OuterRimColor: Color.FromArgb(0x36, 0x0F, 0x10, 0x19),
            TileBackgroundColor: Color.FromArgb(0x22, 0x7A, 0xA2, 0xF7),
            SeparatorColor: Color.FromArgb(0x46, 0xBB, 0x9A, 0xF7),
            RunningDotColor: Color.FromArgb(0xC0, 0xC0, 0xCA, 0xF5),
            ActiveDotColor: Color.FromRgb(0x7A, 0xA2, 0xF7)),

        DockSkin.GruvboxDark => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x28, 0x28, 0x28),
            PillBorderColor: Color.FromArgb(0x5C, 0xFA, 0xBD, 0x2F),
            OuterRimColor: Color.FromArgb(0x36, 0x1D, 0x20, 0x21),
            TileBackgroundColor: Color.FromArgb(0x22, 0xFE, 0x80, 0x19),
            SeparatorColor: Color.FromArgb(0x44, 0xFA, 0xBD, 0x2F),
            RunningDotColor: Color.FromArgb(0xC0, 0xEB, 0xDB, 0xB2),
            ActiveDotColor: Color.FromRgb(0xFA, 0xBD, 0x2F)),

        DockSkin.RosePine => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x19, 0x17, 0x24),
            PillBorderColor: Color.FromArgb(0x62, 0xEB, 0xBC, 0xBA),
            OuterRimColor: Color.FromArgb(0x34, 0x12, 0x10, 0x1A),
            TileBackgroundColor: Color.FromArgb(0x22, 0xC4, 0xA7, 0xE7),
            SeparatorColor: Color.FromArgb(0x44, 0xEB, 0xBC, 0xBA),
            RunningDotColor: Color.FromArgb(0xC0, 0xE0, 0xDE, 0xF4),
            ActiveDotColor: Color.FromRgb(0xEB, 0xBC, 0xBA)),

        DockSkin.CrimsonObsidian => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x16, 0x0B, 0x10),
            PillBorderColor: Color.FromArgb(0x68, 0xF4, 0x3F, 0x5E),
            OuterRimColor: Color.FromArgb(0x38, 0x0B, 0x04, 0x07),
            TileBackgroundColor: Color.FromArgb(0x24, 0xF4, 0x3F, 0x5E),
            SeparatorColor: Color.FromArgb(0x46, 0xFB, 0x71, 0x85),
            RunningDotColor: Color.FromArgb(0xC0, 0xFF, 0xE4, 0xE6),
            ActiveDotColor: Color.FromRgb(0xF4, 0x3F, 0x5E)),

        DockSkin.WarmLatte => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0xF5, 0xEF, 0xE6),
            PillBorderColor: Color.FromArgb(0x78, 0xD9, 0x77, 0x57),
            OuterRimColor: Color.FromArgb(0x24, 0x6B, 0x4E, 0x3D),
            TileBackgroundColor: Color.FromArgb(0x1A, 0xD9, 0x77, 0x57),
            SeparatorColor: Color.FromArgb(0x32, 0x8C, 0x6D, 0x58),
            RunningDotColor: Color.FromArgb(0xA8, 0x43, 0x34, 0x2B),
            ActiveDotColor: Color.FromRgb(0xD9, 0x77, 0x57)),

        DockSkin.MintFrost => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0xE9, 0xF5, 0xF2),
            PillBorderColor: Color.FromArgb(0x78, 0x0D, 0x94, 0x88),
            OuterRimColor: Color.FromArgb(0x24, 0x0F, 0x4C, 0x45),
            TileBackgroundColor: Color.FromArgb(0x1A, 0x14, 0xB8, 0xA6),
            SeparatorColor: Color.FromArgb(0x32, 0x0D, 0x94, 0x88),
            RunningDotColor: Color.FromArgb(0xA8, 0x13, 0x4E, 0x4A),
            ActiveDotColor: Color.FromRgb(0x0D, 0x94, 0x88)),

        DockSkin.DarkGlass or _ => new DockSkinPalette(
            PillBaseColor: Color.FromRgb(0x1A, 0x1C, 0x23),
            PillBorderColor: Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF),
            OuterRimColor: Color.FromArgb(0x28, 0x00, 0x00, 0x00),
            TileBackgroundColor: Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF),
            SeparatorColor: Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF),
            RunningDotColor: Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF),
            ActiveDotColor: Color.FromRgb(0x66, 0xD9, 0xFF))
    };
}
