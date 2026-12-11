using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace OurDock.Models;

public enum AutoHideMode
{
    Never = 0,
    FullscreenOnly = 1,
    FullscreenOrMaximized = 2,
    Always = 3
}

public enum DockAnimationStyle
{
    ScaleUp = 0,
    Bounce = 1,
    GlowLift = 2,
    NeighborWave = 3
}

public enum DockPosition
{
    Bottom = 0,
    Top = 1,
    Left = 2,
    Right = 3
}

public enum MultiDisplayMode
{
    PrimaryOnly = 0,
    ActiveDisplayOnly = 1,
    AllDisplays = 2
}

public enum MultiDisplayAppsMode
{
    AllTaskbars = 0,
    MainAndWhereWindowIsOpen = 1,
    TaskbarWhereWindowIsOpen = 2
}

public enum MultiDisplayPinnedAppsMode
{
    AllDisplays = 0,
    PrimaryOnly = 1
}

public enum BackdropStyle
{
    SolidGlass = 0,
    Acrylic = 1,
    Mica = 2,
    MicaAlt = 3,
    ClassicBlur = 4,
    CustomAcrylic = 5,
    None = 6
}

public enum TopBarTheme
{
    Transparent = 0,
    Light = 1,
    Dark = 2,
    MatchDockSkin = 3
}

public enum TopBarStyle
{
    FullWidth = 0,
    FloatingIslands = 1,
    Notch = 2,
    CornerWings = 3
}

public enum TopBarMediaPosition
{
    Right = 0,
    Center = 1,
    Left = 2
}

public enum TopBarWidgetZone
{
    Right = 0,
    Center = 1,
    Left = 2
}

public enum TopBarClockPosition
{
    Right = 0,
    Center = 1,
    Left = 2
}

public enum TopBarClockFormat
{
    DateAnd24H = 0,
    DateAnd24HSeconds = 1,
    DateAnd12H = 2,
    TimeOnly24H = 3,
    TimeOnly24HSeconds = 4,
    FullDateAndTime = 5,
    Custom = 6
}

public enum SystemTrayMode
{
    QuickPeek = 0,
    NativePopup = 1,
    Disabled = 2
}

public enum AccentColor
{
    Blue = 0,
    Purple = 1,
    Emerald = 2,
    Cyan = 3,
    Rose = 4,
    Amber = 5,
    Indigo = 6,
    Coral = 7,
    Teal = 8,
    Yellow = 9,
    Magenta = 10,
    Custom = 99
}

public enum DockSkin
{
    DarkGlass = 0,
    LightFrosted = 1,
    MidnightOLED = 2,
    OceanBlue = 3,
    NordFrost = 4,
    CyberNeon = 5,
    EmeraldForest = 6,
    SunsetAmber = 7,
    SakuraRose = 8,
    CatppuccinMocha = 9,
    Dracula = 10,
    SolarizedDark = 11,
    Transparent = 12,
    DarkMode = 13,
    LightMode = 14,
    Cyberpunk = 15
}

public sealed class PinnedAppConfig
{
    public string Name { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string CustomIconPath { get; set; } = string.Empty;
    public bool IsSeparator { get; set; } = false;
    public bool IsFolder { get; set; } = false;
}

public sealed class LayoutPreset
{
    public string Name { get; set; } = string.Empty;
    public bool ShowTopBar { get; set; } = true;
    public TopBarStyle TopBarStyle { get; set; } = TopBarStyle.FloatingIslands;
    public double TopBarHeight { get; set; } = 33;
    public TopBarTheme TopBarTheme { get; set; } = TopBarTheme.Transparent;
    public AutoHideMode AutoHideMode { get; set; } = AutoHideMode.Never;
    public DockPosition Position { get; set; } = DockPosition.Bottom;
    public DockSkin DockSkin { get; set; } = DockSkin.DarkGlass;
    public BackdropStyle BackdropStyle { get; set; } = BackdropStyle.Acrylic;
    public AccentColor AccentColor { get; set; } = AccentColor.Blue;
    public string CustomAccentHex { get; set; } = "#0A84FF";
    public bool TintFromWallpaper { get; set; } = false;
    public string UiFontFamily { get; set; } = "Segoe UI";
    public double UiFontSize { get; set; } = 12.0;
    public double IconSize { get; set; } = 40;
    public TopBarClockPosition TopBarClockPosition { get; set; } = TopBarClockPosition.Center;
    public TopBarMediaPosition TopBarMediaPosition { get; set; } = TopBarMediaPosition.Center;
    public List<string> TopBarRightOrder { get; set; } = [];
    public List<string> TopBarHiddenWidgets { get; set; } = [];
    public Dictionary<string, TopBarWidgetZone> TopBarWidgetZones { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class DockConfig
{
    public AutoHideMode AutoHideMode { get; set; } = AutoHideMode.FullscreenOnly;
    public double IconSize { get; set; } = 46;
    public double DockOpacity { get; set; } = 0.85;
    public double BottomOffset { get; set; } = 6;
    public bool ShowEndTaskInMenu { get; set; } = false;
    public bool ShowStartButton { get; set; } = true;
    public bool ShowTopBar { get; set; } = true;
    public TopBarStyle TopBarStyle { get; set; } = TopBarStyle.FloatingIslands;
    public double TopBarHeight { get; set; } = 33;
    public bool LockIconDragging { get; set; } = false;
    public bool RunAtStartup { get; set; } = false;
    public bool HideWindowsTaskbar { get; set; } = false;
    public bool ShowNotificationBadges { get; set; } = true;
    public bool BounceIconOnAttention { get; set; } = true;
    public bool ShowRecycleBin { get; set; } = true;
    public bool CleanIconStyle { get; set; } = true;
    public string CustomAppLogoPath { get; set; } = string.Empty;
    public string CustomStartLogoPath { get; set; } = string.Empty;
    public DockAnimationStyle AnimationStyle { get; set; } = DockAnimationStyle.ScaleUp;
    public DockPosition Position { get; set; } = DockPosition.Bottom;
    public MultiDisplayMode MultiDisplayMode { get; set; } = MultiDisplayMode.PrimaryOnly;
    public MultiDisplayAppsMode MultiDisplayAppsMode { get; set; } = MultiDisplayAppsMode.AllTaskbars;
    public MultiDisplayPinnedAppsMode MultiDisplayPinnedAppsMode { get; set; } = MultiDisplayPinnedAppsMode.AllDisplays;
    public BackdropStyle BackdropStyle { get; set; } = BackdropStyle.Acrylic;
    public DockSkin DockSkin { get; set; } = DockSkin.DarkGlass;
    public AccentColor AccentColor { get; set; } = AccentColor.Blue;
    public string CustomAccentHex { get; set; } = "#0A84FF";
    public bool TintFromWallpaper { get; set; } = false;
    public string UiFontFamily { get; set; } = "Segoe UI";
    public double UiFontSize { get; set; } = 12.0;
    public TopBarTheme TopBarTheme { get; set; } = TopBarTheme.Transparent;
    public TopBarClockPosition TopBarClockPosition { get; set; } = TopBarClockPosition.Center;
    public TopBarMediaPosition TopBarMediaPosition { get; set; } = TopBarMediaPosition.Center;
    public TopBarClockFormat TopBarClockFormat { get; set; } = TopBarClockFormat.DateAnd24H;
    public string CustomClockFormat { get; set; } = "ddd, MMM d  HH:mm";
    public SystemTrayMode SystemTrayMode { get; set; } = SystemTrayMode.NativePopup;
    public bool EnableDebugLogging { get; set; } = false;
    public List<string> TopBarRightOrder { get; set; } =
    [
        "SystemTray",
        "ControlCenter",
        "Battery",
        "Wifi",
        "Profile",
        "SystemStats",
        "Spotlight",
        "Timer",
        "Media",
        "Clock"
    ];
    public List<string> TopBarHiddenWidgets { get; set; } = [];
    public List<string> RecentWallpapers { get; set; } = [];
    public List<LayoutPreset> LayoutPresets { get; set; } = [];
    public Dictionary<string, TopBarWidgetZone> TopBarWidgetZones { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Clock"] = TopBarWidgetZone.Center,
        ["Spotlight"] = TopBarWidgetZone.Center,
        ["SystemStats"] = TopBarWidgetZone.Right,
        ["Profile"] = TopBarWidgetZone.Left
    };
    public List<PinnedAppConfig> PinnedApps { get; set; } = [];
}

public sealed class DockItem : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _executablePath = string.Empty;
    private string _arguments = string.Empty;
    private bool _isPinned;
    private bool _isStartButton;
    private bool _isSeparator;
    private bool _isFolder;
    private bool _isRunning;
    private bool _isActive;
    private bool _isMinimized;
    private IntPtr _windowHandle;
    private ImageSource? _icon;
    private string _badgeText = string.Empty;
    private List<OurDock.Services.RunningWindowInfo> _runningWindows = [];

    public string Name
    {
        get => _name;
        set { if (_name != value) { _name = value; OnPropertyChanged(); } }
    }

    public string ExecutablePath
    {
        get => _executablePath;
        set { if (_executablePath != value) { _executablePath = value; OnPropertyChanged(); } }
    }

    public string Arguments
    {
        get => _arguments;
        set { if (_arguments != value) { _arguments = value; OnPropertyChanged(); } }
    }

    public bool IsPinned
    {
        get => _isPinned;
        set { if (_isPinned != value) { _isPinned = value; OnPropertyChanged(); } }
    }

    public bool IsStartButton
    {
        get => _isStartButton;
        set { if (_isStartButton != value) { _isStartButton = value; OnPropertyChanged(); } }
    }

    public bool IsSeparator
    {
        get => _isSeparator;
        set { if (_isSeparator != value) { _isSeparator = value; OnPropertyChanged(); } }
    }

    public bool IsFolder
    {
        get => _isFolder;
        set { if (_isFolder != value) { _isFolder = value; OnPropertyChanged(); } }
    }

    public bool IsRunning
    {
        get => _isRunning;
        set { if (_isRunning != value) { _isRunning = value; OnPropertyChanged(); } }
    }

    public bool IsActive
    {
        get => _isActive;
        set { if (_isActive != value) { _isActive = value; OnPropertyChanged(); } }
    }

    public bool IsMinimized
    {
        get => _isMinimized;
        set { if (_isMinimized != value) { _isMinimized = value; OnPropertyChanged(); } }
    }

    public IntPtr WindowHandle
    {
        get => _windowHandle;
        set { if (_windowHandle != value) { _windowHandle = value; OnPropertyChanged(); } }
    }

    public ImageSource? Icon
    {
        get => _icon;
        set { if (!Equals(_icon, value)) { _icon = value; OnPropertyChanged(); } }
    }

    public string BadgeText
    {
        get => _badgeText;
        set
        {
            if (_badgeText != value)
            {
                _badgeText = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasBadge));
            }
        }
    }

    public bool HasBadge => !string.IsNullOrEmpty(_badgeText);

    public List<OurDock.Services.RunningWindowInfo> RunningWindows
    {
        get => _runningWindows;
        set
        {
            _runningWindows = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasMultipleWindows));
        }
    }

    public bool HasMultipleWindows => _runningWindows.Count > 1;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
