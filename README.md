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
- **Recycle Bin & Optional Windows Start Button**: Includes a live Recycle Bin icon and an optional Start button on the left side with a matching separator.

### Top Menu Bar
- **Top Bar Styles**: Choose between `Floating Islands`, `Notch`, `Corner Wings`, and `Full-Width Bar`, automatically matching your selected **Skin** and **Backdrop Style**.
- **Flexible Widget Zones & Hover Popups**: Assign widgets to `Left`, `Center`, or `Right` zones, drag and drop to reorder, hover to open popups, and click the same pill to dismiss (clicking outside also closes hover popups):
  - **Clock & Calendar**: Configurable clock formats (`Right`, `Center`, or `Left`) with a live digital Clock & Calendar popup and quick shortcuts to **Notifications**, **Alarms**, and **Date & Time**.
  - **Focus Timer (Pomodoro)**: Live countdown pill in the Top Bar with `25m`/`15m`/`5m`/`1m` presets, `+/- 1m` adjusters, and Start/Pause/Reset controls.
  - **Network & Connectivity**: 2×2 round quick tiles (`Wi-Fi`, `Bluetooth`, `Quick Panel`, `Airplane mode`) with a Wi-Fi scanner (signal bars, lock badge, IP & link speed, connect/disconnect), paired Bluetooth device & battery list, and direct Wi-Fi/Bluetooth radio On/Off switches.
  - **Sound & Volume**: Master volume slider & scroll-wheel control, Output/Input device selectors, Per-App Volume Mixer, and Sound Settings shortcut.
  - **Battery & Power**: Battery %, charging/remaining time, Windows Power Mode switcher, **Display Brightness** slider, and Energy Saver shortcut.
  - **Hardware & System Monitor**: Live CPU/RAM indicators with a Bento Hardware Dashboard (CPU, GPU, RAM, Disk donuts, live Network sparkline, Ping `1.1.1.1`, Battery, Top Processes `CPU | Memory`, and **Pin 📌** mode).
  - **Media Controls**: Minimal player (auto-hides when no media session is active) with animated playing indicator, play/pause, previous/next track, and media popup.
  - **System Tray**: 4-column grid of active tray applications (`Native Popup`), with left-click to open/focus and hover/right-click **End task**, plus `Peek` and Taskbar tray settings.
  - **Spotlight Search (`Alt + Space`)**: Quick app launcher and inline math evaluator.
  - **User Profile & Power**: Windows account avatar/name, **Snap Active Window** (`Left`, `Right`, `Center`, `Maximize`), expandable **System Tools (`Win + X`)**, and session/power actions (`Lock Screen`, `Sign Out`, `Sleep`, `Restart`, `Shut Down`).

### Settings & Diagnostics
- **Grouped Sidebar Preferences**: Resizable preferences window (`General`, `Theme & Style`, `Dock Settings`, `Top Bar Settings`, `Screen & Displays`, `Wallpaper`, `Pinned Apps & Logos`, `Diagnostics & Logs`) with visual Skin & Top Bar Style cards, **Interface Font & Size** picker, **Multi-Display Wallpaper** manager with **Recent Wallpapers**, **1-Click Layout Profiles**, and **About & Update Checker**.
- **Diagnostics & Error Logs**: Captures unhandled exceptions and service warnings/errors to `%LocalAppData%\OurDock\logs\ourdock.log` (auto-rotated at 2 MB) with an in-app log viewer, level filter, search, verbose toggle, copy, and clear controls.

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
