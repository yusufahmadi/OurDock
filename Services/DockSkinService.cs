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
