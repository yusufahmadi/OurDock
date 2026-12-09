# OurDock

A lightweight, macOS-inspired **Dock** and **Top Menu Bar** for Windows 10/11 built with **.NET 8**, **WPF**, and native Win32/WinRT integrations.

## Features

### Dock
- **Pinned Apps, Separators & Folder Stacks**: Drag and drop `.exe`, `.lnk`, or folders directly onto the Dock, or **Import from Taskbar** via **Settings → Pinned Apps & Logos**. Shortcut `.lnk` targets (such as `File Explorer` ↔ `Windows Explorer`) are resolved automatically so running windows merge with their pinned icons.
- **Overflow Button (`⋯`)**: When running unpinned apps exceed the available screen width, extra apps automatically group into a `⋯` overflow tile with a count badge and quick-switch menu.
- **Live Window Tracking & Previews**: Shows running unpinned apps, active window dot indicators, notification badges, attention bounce, and DWM thumbnail previews on hover.
- **Smooth Auto-Hide & Edge Reveal**: Slide/fade animations with fast edge-hover reveal (`Never`, `Fullscreen Only`, `Fullscreen or Maximized`, or `Always`).
- **Position & Multi-Display**: Place the Dock on `Bottom`, `Top`, `Left`, or `Right`, and configure `Primary Display Only`, `Follow Active Display`, or `Show on All Displays`.
- **Skins, Backdrop Blur & Accent Colors**:
  - **Dock Skins**: `Dark Glass`, `Light Frosted`, `Midnight OLED`, `Ocean Blue`, `Nord Frost`, `Cyber Neon`
  - **Backdrop Styles**: `Solid Glass`, `Windows 11 Acrylic`, `Windows 11 Mica`, or `None`
  - **Accent Colors**: `Blue`, `Purple`, `Emerald`, `Cyan`, `Rose`, `Amber`
- **Recycle Bin & Optional Windows Start Button**: Includes a live Recycle Bin icon and an optional Start button on the left side with a matching separator.

### Top Menu Bar
- **Top Bar Styles**: Choose between `Floating Islands`, `Notch`, `Corner Wings`, and `Full-Width Bar`, with `Transparent`, `Light Mode`, `Dark Mode`, or `Match Dock Skin` themes.
- **Flexible Widget Zones & Hover Popups**: Assign widgets to `Left`, `Center`, or `Right` zones, drag and drop to reorder, hover to open popups, and click the same pill to dismiss:
  - **Clock & Calendar**: Configurable clock formats (`Right`, `Center`, or `Left`) with a live digital Clock & Calendar popup and quick shortcuts to **Notifications**, **Alarms**, and **Date & Time**.
  - **Network & Connectivity**: 2×2 round quick tiles (`Wi-Fi`, `Bluetooth`, `Quick Panel`, `Airplane mode`) with a Wi-Fi scanner (signal bars, lock badge, IP & link speed, connect/disconnect), paired Bluetooth device & battery list, and direct Wi-Fi/Bluetooth radio On/Off switches.
  - **Sound & Volume**: Master volume slider & scroll-wheel control, Output/Input device selectors, Per-App Volume Mixer, and Sound Settings shortcut.
  - **Battery & Power**: Battery %, charging/remaining time, Windows Power Mode switcher, **Display Brightness** slider, and Energy Saver shortcut.
  - **System Stats**: Live CPU/RAM indicators with a detailed CPU, RAM, Disk, Network speed, and GPU popup.
  - **Media Controls**: Minimal player with animated playing indicator, play/pause, previous/next track, and media popup.
  - **System Tray**: 4-column grid of active tray applications (`Native Popup`), with left-click to open/focus and hover/right-click **End task**, plus `Quick Peek` and `Disabled` modes.
  - **Spotlight Search (`Alt + Space`)**: Quick app launcher and inline math evaluator.
  - **User Profile & Power**: Windows account avatar/name, **Snap Active Window** (`Left`, `Right`, `Center`, `Maximize`), expandable **System Tools (`Win + X`)**, and session/power actions (`Lock Screen`, `Sign Out`, `Sleep`, `Restart`, `Shut Down`).

### Settings & Diagnostics
- **Grouped Sidebar Preferences**: Organized into `General`, `Dock Settings`, `Top Bar Settings`, `Theme & Style`, `Screen & Displays`, `Pinned Apps & Logos`, and `Diagnostics & Logs`, with live search.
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
