# OurDock — Release Notes

## v1.1.0 (Current Release)

### New in v1.1.0
- **Media Now Playing in Top Bar:** Displays the active track title & artist (Spotify, Chrome/YouTube, VLC, etc.) beside `⏮ ▶/⏸ ⏭` via Windows Media Session API (`GlobalSystemMediaTransportControlsSessionManager`).
- **Per-App Volume Mixer in Control Center:** Lists active audio-playing applications inside Control Center with individual app icons, mute buttons, and volume sliders (`IAudioSessionManager2` / `ISimpleAudioVolume`).
- **Spotlight Quick Launcher (`Alt + Space` or `🔍` in Top Bar):** Centered floating launcher with instant Start Menu app search, built-in math calculator (`= 25 * 4`), OurDock commands, and web search fallback.
- **Window Attention Bounce:** Background apps smoothly double-bounce on the dock when flashing (`HSHELL_FLASH`) or receiving new unread badge counts (toggleable in **Preferences $\rightarrow$ Look & Behaviour**).
- **System Tray Access & Minimized Indicator:** Top Bar `⌃` button supporting **Quick Tray Peek** (default) and **Native Tray Popup (UIA)**, plus subtle dimming on minimized dock icons.

---

## v1.0.0

### Core Dock & Window Management
- **Floating Glassmorphic Dock & Native Windows 11 Blur:** Borderless translucent dock with synchronized DWM backdrop layer supporting **Solid Glass**, **Windows 11 Acrylic Blur**, and **Windows 11 Mica** without clipping hover animations.
- **Single-Instance Guard & Crash Logging:** Enforces a single active instance via `Mutex` (`Local\OurDock_SingleInstance_Mutex`) and logs unhandled exceptions to `%AppData%\OurDock\crash.log`.
- **Live Window Preview (`DwmRegisterThumbnail`) & Multi-Window Switcher:** Hovering any running app icon displays real-time GPU thumbnails for up to 5 open windows, with per-window close (`✕`) and click-to-focus/restore.
- **Pinned & Running Apps Sync:** Shows pinned apps, custom separators, unpinned running apps, and active/running indicator dots.
- **Drag-to-Reorder & Drag-to-Pin:** Drag pinned icons or separators directly on the dock to reorder (with **Lock icon dragging** toggle), or drop `.exe`/`.lnk` files onto the dock to pin.
- **Friendly App Names & Notification Badges:** Resolves human-readable names from `FileVersionInfo`/`.lnk` shortcuts and displays unread notification badges parsed from window titles.
- **Windows Start Button & Recycle Bin:** Optional Windows Start Menu button before File Explorer and dynamic empty/full Recycle Bin on the far right (with Open, Empty, Hide actions).

### Top Menu Bar & Interactive Widgets
- **Multi-Monitor Top Menu Bar:** Slim top bar rendered across all displays, displaying active foreground app name, media controls, CPU %, RAM %, and Battery %.
- **3 Top Bar Themes:** **Transparent**, **Light Mode**, and **Dark Mode**.
- **Flexible Clock Position & Formatting:** Place the clock on the **Right**, **Center (macOS style)**, or **Left**, with 6 date/time presets plus **Custom Format...** support.
- **Calendar & Clock Flyout:** Click the Top Bar clock for a live digital clock, interactive monthly calendar, and shortcuts to Windows Notifications (`Win + N`) and Date & Time settings.
- **Control Center & Scroll-Volume:** Scroll over the Top Bar volume icon to adjust master volume (`±4%`), or click it to open Master Volume, Brightness, Wi-Fi (with SSID), Bluetooth, Quick Panel (`Win + A`), and Sound Output.

### Context Menus, Multi-Display & Preferences
- **Modern Dark Rounded Menu & Tooltips:** Dedicated top-level menu (`DockMenuWindow`) and rounded dark tooltips, featuring **`Add an app icon`**, **`Add a separator`**, **`Show/Hide taskbar`**, **`Lock icon dragging`**, **`Restart dock`**, **`Run as administrator`**, **`Restart as administrator`**, **`Quit {App}`**, and optional **`End task`**.
- **4 Hover Animations + Click Pulse:** *Scale Up*, *Bounce*, *Glow & Lift*, and continuous 60/120Hz *Neighbor Wave*.
- **4-Side Positioning & Multi-Display:** Place the dock on **Bottom**, **Top**, **Left**, or **Right** across **Primary Display Only**, **Active Display Only**, or **All Displays**.
- **Smart Auto-Hide & Windows Taskbar Integration:** 4 auto-hide modes with edge-hover peek, 2-second click grace delay, **Run at Windows startup**, and **Hide default Windows taskbar**.
- **macOS-Style Two-Pane Preferences + Live Search:** Categorized sidebar, real-time search filter, toggle switches, custom logo pickers, and **Export / Import Preferences (`.json`)**.
