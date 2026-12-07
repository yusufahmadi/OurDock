# OurDock

A lightweight, macOS-inspired **Dock** and **Top Menu Bar** for Windows 10/11 built with **.NET 8**, **WPF**, and native Win32/WinRT integrations.

## Features

### Dock
- **Pinned Apps, Separators & Folder Stacks**: Drag and drop `.exe`, `.lnk`, or folders directly onto the Dock (or add them via **Settings → Pinned Apps**). Clicking a pinned folder opens a **Folder Stack** popup with native shell icons.
- **Live Window Tracking & Previews**: Shows running unpinned apps, active window dot indicators, notification badges, attention bounce, and DWM thumbnail previews on hover.
- **Smooth Auto-Hide & Edge Reveal**: Slide/fade animations with fast edge-hover reveal (`Never`, `Fullscreen Only`, `Fullscreen or Maximized`, or `Always`).
- **Position & Multi-Display**: Place the Dock on `Bottom`, `Top`, `Left`, or `Right`, and configure `Primary Display Only`, `Follow Active Display`, or `Show on All Displays`.
- **Skins, Backdrop Blur & Accent Colors**:
  - **6 Dock Skins**: `Dark Glass`, `Light Frosted`, `Midnight OLED`, `Ocean Blue`, `Nord Frost`, `Cyber Neon`
  - **3 Backdrop Styles**: `Solid Glass`, `Windows 11 Acrylic`, `Windows 11 Mica`
  - **6 Accent Colors**: `Blue`, `Purple`, `Emerald`, `Cyan`, `Rose`, `Amber`
- **Recycle Bin & Optional Windows Start Button**: Includes a live Recycle Bin icon and an optional Start button on the left side with a matching separator.

### Top Menu Bar
- **Logo Menu (Left)**: Quick access to Preferences, Hide Top Bar, Restart Dock, Lock Screen, Sleep, Restart, Shut Down, and Quit.
- **Active App & Clock**: Displays the foreground app name and configurable Clock (`Right`, `Center`, or `Left`) with preset or custom formats plus a live **Calendar & Clock** popup.
- **Reorderable & Toggleable Right Widgets**: Drag and drop right-side widgets directly on the bar to reorder them, or toggle each widget on/off in **Settings → Appearance**:
  - **Media Controls**: Play/pause, previous/next track, and clickable now-playing track title to focus the media player.
  - **System Stats & Battery**: Live CPU %, RAM %, and battery/charging status.
  - **Spotlight Search (`Alt + Space`)**: Quick app launcher and inline math evaluator.
  - **System Tray**: `Quick Peek` (native tray reveal), `Native Popup` (UIA tray popup), or `Disabled`.
  - **Control Center**: Wi-Fi/Network, Bluetooth, Volume slider & scroll-wheel control, Display Brightness, and Per-App Volume Mixer.
  - **User Profile & Power**: Windows account avatar/name, quick settings, **Snap Active Window** (`Left`, `Right`, `Center`, `Maximize`), expandable **System Tools (`Win + X`)**, and session/power actions (`Lock Screen`, `Sign Out`, `Sleep`, `Restart`, `Shut Down`).
- **Top Bar Themes**: `Transparent`, `Light Mode`, `Dark Mode`, or `Match Dock Skin`.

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
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -o publish
```

## Configuration

Preferences are stored automatically in:
```text
%APPDATA%\OurDock\config.json
```
You can also **Export** and **Import** your configuration JSON from **Settings → General**.
