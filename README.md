# OurDock

A lightweight, macOS-inspired **Dock** and **Top Menu Bar** for Windows 10/11 built with **.NET 8**, **WPF**, and native Win32/WinRT integrations.

## Features

### Dock
- **Pinned Apps, Separators & Folder Stacks**: Drag and drop `.exe`, `.lnk`, or folders directly onto the Dock, or **Import from Taskbar** via **Settings → Pinned Apps & Logos**. Shortcut `.lnk` targets (such as `File Explorer` ↔ `Windows Explorer`) are resolved automatically so running windows merge with their pinned icons.
- **Folder Stack Search**: Built-in instant search box and `Open in Explorer` button in Folder Stack popups.
- **Overflow Pagination (`⋯`) & Scroll Wheel**: When running unpinned apps exceed 80% of the screen width/height, extra apps paginate cleanly with a `⋯` button (or mouse wheel scroll).
- **Live Window Tracking & Previews**: Shows running unpinned apps, elongated active pill & multi-window dot indicators, notification badges, attention bounce, and DWM thumbnail previews on hover.
- **Smooth Auto-Hide & Edge Reveal**: Slide/fade animations with fast edge-hover reveal (`Never`, `Fullscreen Only`, `Fullscreen or Maximized`, or `Always`).
- **Position & Multi-Display**: Place the Dock on `Bottom`, `Top`, `Left`, or `Right`, and configure `Primary Display Only`, `Follow Active Display`, or `Show on All Displays`.
- **Skins, Clean Icons, Backdrop Blur & Accent Colors**:
  - **16 Skins**: `Dark Glass`, `Light Frosted`, `Midnight OLED`, `Ocean Blue`, `Nord Frost`, `Cyber Neon`, `Emerald Forest`, `Sunset Amber`, `Sakura Rose`, `Catppuccin Mocha`, `Dracula`, `Solarized Dark`, `Transparent`, `Dark Mode`, `Light Mode`, `Cyberpunk`
  - **Clean Icon Style**: macOS-style icon layout without tile boxes and full icon fill.
  - **Backdrop Styles**: `Solid Glass`, `Windows 11 Acrylic`, `Windows 11 Mica`, `Windows 11 Mica Alt`, `Classic Blur`, `Custom Acrylic`, or `None` (applied to both Dock and Top Bar).
  - **Accent Colors**: 11 built-in presets, **Custom Color Picker**, and **Tint from Wallpaper**.
- **Recycle Bin, Preferences & Optional Windows Start Button**: Includes a live Recycle Bin icon, an optional **Preferences** shortcut on the right side of the Dock, and an optional Start button on the left side with matching separators.

### Top Menu Bar
- **Top Bar Styles & Popup Trigger Modes**: Choose between `Floating Islands`, `Notch`, `Corner Wings`, and `Full-Width Bar`, automatically matching your selected **Skin** and **Backdrop Style**. Configure **Popup Trigger Mode** (`Click Only`, `Hover Switch`, or `Always Hover`) and **Popup Skin Matching** so popups follow your active Dock/Top Bar skin and opacity.
- **Flexible Widget Zones, Sorting & Multi-Display Visibility**: Assign widgets to `Left`, `Center`, or `Right` zones, drag and drop or use `▲`/`▼` buttons in Preferences to reorder (with **Reset Order**), and control multi-display visibility globally (`All Displays`, `Primary Only - Keep Clock`, `Primary Only - Strict`) or per-pill.
- **Status Pill Modes (`Separate` or `Merged` Control Center)**:
  - **Separate**: Dedicated `Wi-Fi / Bluetooth`, `Sound`, and `Battery / Power` pills.
  - **Merged Control Center**: Unified status pill opening a compact Control Center with quick tiles (`Wi-Fi`, `Bluetooth`, `Airplane`, `Energy Saver`, `Notification`, `Quick Panel`), **Battery & Power Mode**, **Display Brightness** (auto-disables Energy Saver when dragged above 70%), **Sound** slider & submenu mixer, and header Settings shortcut. Back buttons return seamlessly to the merged panel.
- **Volume Mini OSD & Inline Indicator**: Scrolling over the volume pill adjusts volume with an inline `%` indicator and optional floating **Volume Mini OSD** (also reacts to external volume changes; automatically suppressed while Sound/Control Center popups are open and synced to their sliders).
- **Clock, Calendar & Focus Timer**: Configurable clock formats (including custom format strings) positioned `Right`, `Center`, or `Left`, with a live digital Clock & Calendar popup and quick shortcuts to **Alarms** and **Date & Time**.
- **Notification Center & Live Toast Banners**: Dedicated Notifications pill & popup with **Do Not Disturb (`DND`)**, **per-app mute**, click-to-focus/open source app, expandable Snipping Tool screenshot previews, reliable **Clear All**, `Win+N` shortcut, and optional floating toast banners.
- **Window Manager**: List active windows and move open windows across monitors directly from the Top Bar with automatic focus.
- **Focus Timer (Pomodoro)**: Live countdown pill in the Top Bar with `25m`/`15m`/`5m`/`1m` presets, `+/- 1m` adjusters, and Start/Pause/Reset controls.
- **Network & Connectivity**: Quick tiles (`Wi-Fi`, `Bluetooth`, `Quick Panel`, `Airplane mode`) with a Wi-Fi scanner (signal bars, lock badge, IP & link speed, connect/disconnect), paired Bluetooth device & battery list, and direct Wi-Fi/Bluetooth radio On/Off switches.
- **Sound & Volume**: Master volume slider & scroll-wheel control (plus mouse-wheel adjustment directly on Control Center/Audio/Brightness sliders), Output/Input device selectors, Per-App Volume Mixer, and Sound Settings shortcut.
- **Battery & Power**: Battery %, charging/remaining time, Windows Power Mode switcher, **Display Brightness** slider, and **Energy Saver** toggle (`70%`/`90%` brightness with smooth transition delay).
- **Hardware & System Monitor**: Live CPU/RAM indicators with a Bento Hardware Dashboard (CPU, GPU, RAM, Disk donuts, live Network sparkline, Ping `1.1.1.1`, Battery, Top Processes `CPU | Memory`, and **Pin 📌** mode).
- **Media Controls, Notch Expand & Live Lyrics**: Fixed-width auto-hiding music pill with 5-bar auto-contrast **Mirror Waveform**, 4 **running-text marquee modes** (`Scroll & Pause`, `Continuous Loop`, `Ping-Pong`, `Static Ellipsis`), and active synced lyric display when the popup is closed. Choose between `Compact` and `Notch Expand` popup styles with **real-time audio beat visualizers** and an inline **5-line Lyrics panel** via LRCLIB.
- **Fast Wallpaper Switcher (`Alt + W` / Top Bar)**: Full-screen multi-display wallpaper switcher that targets your **active cursor monitor** by default (or `All Displays` / specific displays). Features **6 Switcher Styles** (`Slant`, `Coverflow`, `Deck`, `Liquid`, `Orbit`, `Strip`), **16 Transition Effects** (`Whip`, `Glitch`, `Wrap`, `Burn`, `Freeze`, `Dust`, `Flow`, `Anime`, `Breathe`, `Random`, `Fade`, `Circle`, `Slide`, `Zoom`, `Ink`, `Slash`) with **Live Preview**, **Favorites (`V` / `Q`)**, **Folder Collection (`F`)**, and **Random (`R`)**.
- **System Tray**: 4-column grid of active tray applications (`Native Popup`) with high-resolution executable icons plus Windows `IconSnapshot` fallback for Store/wrapper apps, left-click OurDock tray icon to open Settings directly, hover/right-click **End task**, plus `Peek` and Taskbar tray settings.
- **Spotlight Search (`Alt + Space`)**: Quick app launcher, inline math evaluator, and horizontal **Quick Pin** strip (`Dock Pinned`, `Custom`, or `Both` — manageable in Settings).
- **User Profile & Modern Confirmation Dialogs**: Windows account avatar/name, **Snap Active Window** (`Left`, `Right`, `Center`, `Maximize`), expandable **System Tools (`Win + X`)**, and session/power actions (`Lock Screen`, `Sign Out`, `Sleep`, `Restart`, `Shut Down`) with modern skin-matched confirmation dialogs.

### Telegram Remote Control & Monitoring
- **Dedicated `Telegram Remote` Settings Page**: Long-polling Telegram bot (`HttpClient`, no external server or port forwarding required) with **Windows DPAPI per-user Bot Token encryption**, **Allowed Chat IDs** whitelist + **Detect Chat ID** helper, and **Send Test** button.
- **Interactive Inline Keyboard (`/menu`)**: Monitor system status (`/status`, `/top`), capture screen (`/screenshot`), control media/volume/brightness (`/media`, `/vol`, `/mute`, `/brightness`), manage open apps (`/apps`, `/kill`), switch wallpaper (`/wallpaper`), and execute power actions (`/lock`, `/screenoff`, `/sleep`, `/restart`, `/shutdown`, `/cancelshutdown`) with inline confirmation buttons.
- **Proactive Alerts**: Optional startup online ping, low battery threshold warning, and Windows notification forwarding.

### Settings, Performance & Diagnostics
- **Grouped Sidebar Preferences**: Resizable preferences window with global slim rounded scrollbars (`General`, `Theme & Style`, `Dock`, `Displays`, `Top Bar & Clock`, `Media & Music`, `Notifications & OSD`, `Spotlight`, `Wallpaper`, `Apps & Logos`, `Telegram Remote`, `Diagnostics & Logs`), **live search keyword highlighting**, **real-time widget ↔ Preferences sync**, visual Skin & Top Bar Style cards, **Interface Font & Size** picker, **1-Click Layout Profiles**, **Live Performance** panel, and **In-App Auto-Updater** (`Update Now` with progress bar & automatic self-replace).
- **Optimized Background Engine**: Shared `TopBarDataHub` polling, `SetWinEventHook`-driven `WindowSnapshotService`, cached Core Audio/SMTC/WLAN/Power APIs, and **Power Saving Mode** toggle significantly reduce idle CPU and RAM usage across multi-monitor setups.
- **Diagnostics & Daily Error Logs**: Captures unhandled exceptions and service warnings/errors to daily rotated log files at `%LocalAppData%\OurDock\logs\ourdock-YYYY-MM-DD.log` (7-day retention) with an in-app log viewer, level filter, search, verbose toggle, copy, and clear controls.

## Requirements
- Windows 10 (build 19041+) or Windows 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (for building from source)

## Build & Run

```powershell
# Build and run in Release mode
dotnet build OurDock.csproj -c Release
dotnet run --project OurDock.csproj -c Release
```

## Publish Single-File Executable

```powershell
dotnet publish OurDock.csproj -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -o publish
```

## Configuration

Preferences are stored automatically in:
```text
%APPDATA%\OurDock\config.json
```
You can also **Export** and **Import** your configuration JSON from **Settings → General**.
