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

public enum TopBarPopupTriggerMode
{
    ClickOnly = 0,
    HoverSwitch = 1,
    AlwaysHover = 2
}

public enum TopBarWidgetsDisplayMode
{
    AllDisplays = 0,
    PrimaryOnlyKeepClock = 1,
    PrimaryOnlyStrict = 2
}

public enum WidgetDisplayOverride
{
    UseGlobal = 0,
    AllDisplays = 1,
    PrimaryOnly = 2
}

public enum MusicWidgetStyle
{
    Compact = 0,
    NotchExpand = 1
}

public enum MusicMarqueeMode
{
    ScrollAndPause = 0,
    ContinuousLoop = 1,
    PingPong = 2,
    StaticEllipsis = 3
}

public enum MusicVisualizerMode
{
    Off = 0,
    AnimatedBars = 1,
    BeatSyncBars = 2,
    AmbientGlow = 3,
    AlbumArtGlow = 4,
    HeartbeatEcg = 5,
    SiriWave = 6,
    MirrorWaveform = 7,
    PulsingRings = 8,
    AuroraFlow = 9,
    FloatingParticles = 10
}

public enum SpotlightPinSource
{
    DockPinned = 0,
    Custom = 1,
    Both = 2
}

public enum StartMenuLayoutMode
{
    CompactFloating = 0,
    FullscreenLaunchpad = 1,
    PeriodicTable = 2
}

public enum StartMenuViewMode
{
    SeparateTabs = 0,
    Combined = 1
}

public enum StartMenuFolderStyle
{
    Grid2x2 = 0,
    Grid3x3 = 1,
    StackedFan = 2,
    FolderBadge = 3
}

public sealed class StartMenuFolderConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Folder";
    public List<PinnedAppConfig> Apps { get; set; } = [];
}

public enum StatusPillMode
{
    Separate = 0,
    Merged = 1
}

public enum WallpaperSwitcherStyle
{
    Slant = 0,
    Coverflow = 1,
    Deck = 2,
    Liquid = 3,
    Orbit = 4,
    Strip = 5,
    Hexagon = 6
}

public enum WallpaperTransitionEffect
{
    Whip = 0,
    Glitch = 1,
    Wrap = 2,
    Burn = 3,
    Freeze = 4,
    Dust = 5,
    Flow = 6,
    Anime = 7,
    Breathe = 8,
    Random = 9,
    Fade = 10,
    Circle = 11,
    Slide = 12,
    Zoom = 13,
    Ink = 14,
    Slash = 15
}

public enum WallpaperTargetMode
{
    CursorMonitor = 0,
    AllDisplays = 1
}

public sealed class SpotlightPinItem
{
    public string Name { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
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
    Cyberpunk = 15,
    TokyoNight = 16,
    GruvboxDark = 17,
    RosePine = 18,
    CrimsonObsidian = 19,
    WarmLatte = 20,
    MintFrost = 21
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
    public TopBarStyle TopBarStyle { get; set; } = TopBarStyle.CornerWings;
    public double TopBarHeight { get; set; } = 33;
    public TopBarPopupTriggerMode TopBarPopupTriggerMode { get; set; } = TopBarPopupTriggerMode.HoverSwitch;
    public TopBarTheme TopBarTheme { get; set; } = TopBarTheme.Dark;
    public AutoHideMode AutoHideMode { get; set; } = AutoHideMode.FullscreenOrMaximized;
    public DockPosition Position { get; set; } = DockPosition.Bottom;
    public DockSkin DockSkin { get; set; } = DockSkin.MidnightOLED;
    public BackdropStyle BackdropStyle { get; set; } = BackdropStyle.SolidGlass;
    public AccentColor AccentColor { get; set; } = AccentColor.Custom;
    public string CustomAccentHex { get; set; } = "#AF1B47";
    public bool TintFromWallpaper { get; set; } = false;
    public string UiFontFamily { get; set; } = "SF Pro Text";
    public double UiFontSize { get; set; } = 12.0;
    public double IconSize { get; set; } = 28;
    public double? DockOpacity { get; set; }
    public double? BottomOffset { get; set; }
    public bool? ShowEndTaskInMenu { get; set; }
    public bool? ShowStartButton { get; set; }
    public bool? LockIconDragging { get; set; }
    public bool? ShowNotificationBadges { get; set; }
    public bool? BounceIconOnAttention { get; set; }
    public bool? ShowRecycleBin { get; set; }
    public bool? ShowPreferencesInDock { get; set; }
    public bool? CleanIconStyle { get; set; }
    public DockAnimationStyle? AnimationStyle { get; set; }
    public MultiDisplayMode? MultiDisplayMode { get; set; }
    public MultiDisplayAppsMode? MultiDisplayAppsMode { get; set; }
    public MultiDisplayPinnedAppsMode? MultiDisplayPinnedAppsMode { get; set; }
    public TopBarClockPosition TopBarClockPosition { get; set; } = TopBarClockPosition.Right;
    public TopBarMediaPosition TopBarMediaPosition { get; set; } = TopBarMediaPosition.Center;
    public TopBarClockFormat? TopBarClockFormat { get; set; }
    public string? CustomClockFormat { get; set; }
    public SystemTrayMode? SystemTrayMode { get; set; }
    public bool? ShowVolumeOsdOnExternalChange { get; set; }
    public bool? EnablePowerSavingMode { get; set; }
    public bool? PopupsMatchSkin { get; set; }
    public TopBarWidgetsDisplayMode? TopBarWidgetsDisplayMode { get; set; }
    public Dictionary<string, WidgetDisplayOverride>? TopBarWidgetDisplayOverrides { get; set; }
    public MusicWidgetStyle? MusicWidgetStyle { get; set; }
    public MusicMarqueeMode? MusicMarqueeMode { get; set; }
    public MusicVisualizerMode? MusicVisualizerMode { get; set; }
    public bool? ShowMusicLyrics { get; set; }
    public StatusPillMode? TopBarStatusPillMode { get; set; }
    public WallpaperSwitcherStyle? WallpaperSwitcherStyle { get; set; }
    public WallpaperTransitionEffect? WallpaperTransitionEffect { get; set; }
    public WallpaperTargetMode? WallpaperTargetMode { get; set; }
    public SpotlightPinSource? SpotlightPinSource { get; set; }
    public List<string> TopBarRightOrder { get; set; } = [];
    public List<string> TopBarHiddenWidgets { get; set; } = [];
    public Dictionary<string, TopBarWidgetZone> TopBarWidgetZones { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class DockConfig
{
    public AutoHideMode AutoHideMode { get; set; } = AutoHideMode.FullscreenOrMaximized;
    public double IconSize { get; set; } = 28;
    public double DockOpacity { get; set; } = 0.95;
    public double BottomOffset { get; set; } = 4;
    public bool ShowEndTaskInMenu { get; set; } = true;
    public bool ShowStartButton { get; set; } = true;
    public bool UseCustomStartMenu { get; set; } = true;
    public bool InterceptWindowsKey { get; set; } = true;
    public StartMenuLayoutMode StartMenuLayoutMode { get; set; } = StartMenuLayoutMode.CompactFloating;
    public StartMenuViewMode StartMenuViewMode { get; set; } = StartMenuViewMode.SeparateTabs;
    public StartMenuFolderStyle StartMenuFolderStyle { get; set; } = StartMenuFolderStyle.Grid2x2;
    public bool StartMenuGroupByAlphabet { get; set; } = false;
    public int StartMenuCompactColumns { get; set; } = 6;
    public int StartMenuFullscreenColumns { get; set; } = 7;
    public List<PinnedAppConfig> StartMenuPinnedApps { get; set; } = [];
    public List<StartMenuFolderConfig> StartMenuFolders { get; set; } = [];
    public List<string> StartMenuHiddenApps { get; set; } = [];
    public bool ShowTopBar { get; set; } = true;
    public TopBarStyle TopBarStyle { get; set; } = TopBarStyle.CornerWings;
    public double TopBarHeight { get; set; } = 33;
    public TopBarPopupTriggerMode TopBarPopupTriggerMode { get; set; } = TopBarPopupTriggerMode.HoverSwitch;
    public bool LockIconDragging { get; set; } = true;
    public bool RunAtStartup { get; set; } = true;
    public bool HideWindowsTaskbar { get; set; } = true;
    public bool ShowNotificationBadges { get; set; } = false;
    public bool BounceIconOnAttention { get; set; } = true;
    public bool ShowRecycleBin { get; set; } = true;
    public bool ShowPreferencesInDock { get; set; } = true;
    public bool CleanIconStyle { get; set; } = true;
    public string CustomAppLogoPath { get; set; } = string.Empty;
    public string CustomStartLogoPath { get; set; } = string.Empty;
    public DockAnimationStyle AnimationStyle { get; set; } = DockAnimationStyle.ScaleUp;
    public DockPosition Position { get; set; } = DockPosition.Bottom;
    public MultiDisplayMode MultiDisplayMode { get; set; } = MultiDisplayMode.ActiveDisplayOnly;
    public MultiDisplayAppsMode MultiDisplayAppsMode { get; set; } = MultiDisplayAppsMode.MainAndWhereWindowIsOpen;
    public MultiDisplayPinnedAppsMode MultiDisplayPinnedAppsMode { get; set; } = MultiDisplayPinnedAppsMode.PrimaryOnly;
    public BackdropStyle BackdropStyle { get; set; } = BackdropStyle.SolidGlass;
    public DockSkin DockSkin { get; set; } = DockSkin.MidnightOLED;
    public AccentColor AccentColor { get; set; } = AccentColor.Custom;
    public string CustomAccentHex { get; set; } = "#AF1B47";
    public bool TintFromWallpaper { get; set; } = false;
    public string UiFontFamily { get; set; } = "SF Pro Text";
    public double UiFontSize { get; set; } = 12.0;
    public TopBarTheme TopBarTheme { get; set; } = TopBarTheme.Dark;
    public TopBarClockPosition TopBarClockPosition { get; set; } = TopBarClockPosition.Right;
    public TopBarMediaPosition TopBarMediaPosition { get; set; } = TopBarMediaPosition.Center;
    public TopBarClockFormat TopBarClockFormat { get; set; } = TopBarClockFormat.Custom;
    public string CustomClockFormat { get; set; } = "dddd, d MMM \u23F0 HH:mm:ss";
    public SystemTrayMode SystemTrayMode { get; set; } = SystemTrayMode.NativePopup;
    public bool EnableDebugLogging { get; set; } = false;
    public bool ShowVolumeOsdOnExternalChange { get; set; } = true;
    public bool EnablePowerSavingMode { get; set; } = true;
    public bool PopupsMatchSkin { get; set; } = true;
    public TopBarWidgetsDisplayMode TopBarWidgetsDisplayMode { get; set; } = TopBarWidgetsDisplayMode.AllDisplays;
    public Dictionary<string, WidgetDisplayOverride> TopBarWidgetDisplayOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Media"] = WidgetDisplayOverride.PrimaryOnly,
        ["SystemStats"] = WidgetDisplayOverride.PrimaryOnly,
        ["Timer"] = WidgetDisplayOverride.PrimaryOnly
    };
    public MusicWidgetStyle MusicWidgetStyle { get; set; } = MusicWidgetStyle.NotchExpand;
    public MusicMarqueeMode MusicMarqueeMode { get; set; } = MusicMarqueeMode.ContinuousLoop;
    public MusicVisualizerMode MusicVisualizerMode { get; set; } = MusicVisualizerMode.FloatingParticles;
    public bool ShowMusicLyrics { get; set; } = true;
    public bool ShowNotificationToastBanners { get; set; } = true;
    public bool NotificationDoNotDisturb { get; set; } = false;
    public List<string> MutedNotificationApps { get; set; } = [];
    public StatusPillMode TopBarStatusPillMode { get; set; } = StatusPillMode.Merged;
    public SpotlightPinSource SpotlightPinSource { get; set; } = SpotlightPinSource.DockPinned;
    public List<SpotlightPinItem> SpotlightCustomPins { get; set; } = [];
    public List<string> TopBarRightOrder { get; set; } =
    [
        "SystemStats",
        "Spotlight",
        "Media",
        "SystemTray",
        "Timer",
        "Wifi",
        "Battery",
        "Clock",
        "ControlCenter",
        "Wallpaper",
        "WindowManager",
        "Notifications",
        "Profile"
    ];
    public List<string> TopBarHiddenWidgets { get; set; } = ["Wallpaper"];
    public string WallpaperFolderPath { get; set; } = string.Empty;
    public WallpaperSwitcherStyle WallpaperSwitcherStyle { get; set; } = WallpaperSwitcherStyle.Slant;
    public WallpaperTransitionEffect WallpaperTransitionEffect { get; set; } = WallpaperTransitionEffect.Fade;
    public WallpaperTargetMode WallpaperTargetMode { get; set; } = WallpaperTargetMode.CursorMonitor;
    public bool EnableWallpaperSwitcherHotkey { get; set; } = true;
    public List<string> FavoriteWallpapers { get; set; } = [];
    public List<string> RecentWallpapers { get; set; } = [];
    public List<LayoutPreset> LayoutPresets { get; set; } = [];
    public Dictionary<string, TopBarWidgetZone> TopBarWidgetZones { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Clock"] = TopBarWidgetZone.Right,
        ["Spotlight"] = TopBarWidgetZone.Center,
        ["SystemStats"] = TopBarWidgetZone.Left,
        ["Profile"] = TopBarWidgetZone.Right
    };
    public List<PinnedAppConfig> PinnedApps { get; set; } = [];

    // Telegram Remote Control & Monitoring
    public bool EnableTelegramBot { get; set; } = false;
    public string TelegramBotToken { get; set; } = string.Empty;
    public List<long> TelegramAllowedChatIds { get; set; } = [];
    public bool TelegramAllowMonitoring { get; set; } = true;
    public bool TelegramAllowScreenshot { get; set; } = true;
    public bool TelegramAllowPowerControl { get; set; } = true;
    public bool TelegramAllowMediaAndAudio { get; set; } = true;
    public bool TelegramAllowAppControl { get; set; } = true;
    public bool TelegramConfirmPowerActions { get; set; } = true;
    public bool TelegramNotifyOnStartup { get; set; } = false;
    public int TelegramLowBatteryAlertPercent { get; set; } = 20;
    public bool TelegramForwardNotifications { get; set; } = false;

    // Auto-Updater
    public bool AutoCheckForUpdates { get; set; } = true;
    public DateTime? LastUpdateCheckUtc { get; set; }

    // Context Menus (Right-Click Show / Hide)
    public bool EnableDockRightClickMenu { get; set; } = true;
    public bool EnableTopBarRightClickMenu { get; set; } = true;
    public bool EnableTopBarPillRightClickMenu { get; set; } = true;
    public bool EnableActiveAppClickMenu { get; set; } = true;
    public bool ContextMenuShowTaskbarToggle { get; set; } = true;
    public bool ContextMenuShowLockDragging { get; set; } = true;
    public bool ContextMenuShowHideTopBar { get; set; } = true;
    public bool ContextMenuShowResetWidgetOrder { get; set; } = true;
    public bool ContextMenuShowTaskManager { get; set; } = true;
    public bool ContextMenuShowRestart { get; set; } = true;
    public bool ContextMenuShowQuit { get; set; } = true;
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
