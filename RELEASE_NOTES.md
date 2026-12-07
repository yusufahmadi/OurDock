# OurDock — Release Notes

## v1.0.0 (Current Release)

### Core Dock & Window Management
- **Floating Glassmorphic Dock & Native Windows 11 Blur:** Borderless translucent dock with synchronized DWM backdrop layer supporting **Solid Glass**, **Windows 11 Acrylic Blur**, and **Windows 11 Mica** without clipping hover animations.
- **Single-Instance Guard & Crash Logging:** Enforces a single active instance via `Mutex` (`Local\OurDock_SingleInstance_Mutex`) and logs unhandled exceptions to `%AppData%\OurDock\crash.log`.
- **Live Window Preview (`DwmRegisterThumbnail`) & Multi-Window Switcher:** Hovering any running app icon displays real-time GPU thumbnails for up to 5 open windows, with per-window close (`✕`) and click-to-focus/restore; clicking a multi-window dock icon cycles windows.
- **Pinned & Running Apps Sync:** Shows pinned apps, custom separators, unpinned running apps, and active/running indicator dots.
- **Drag-to-Reorder & Drag-to-Pin:** Drag pinned icons or separators directly on the dock to reorder (with **Lock icon dragging** toggle), or drop `.exe`/`.lnk` files onto the dock to pin.
- **Friendly App Names & Notification Badges:** Resolves human-readable names from `FileVersionInfo`/`.lnk` shortcuts and displays unread notification badges parsed from window titles.
- **Windows Start Button & Recycle Bin:** Optional Windows Start Menu button before File Explorer and dynamic empty/full Recycle Bin on the far right (with Open, Empty, Hide actions).

### Top Menu Bar & Interactive Widgets
- **Multi-Monitor Top Menu Bar:** Optional slim top bar rendered across all displays, displaying the active foreground app name, media transport controls (`⏮`, `⏯`, `⏭`), live CPU %, RAM %, and Battery %.
- **3 Top Bar Themes:** **Transparent**, **Light Mode**, and **Dark Mode**.
- **Flexible Clock Position & Formatting:** Place the clock on the **Right**, **Center (macOS style)**, or **Left**, with 6 date/time presets plus **Custom Format...** support.
- **Calendar & Clock Flyout:** Click the Top Bar clock to open a live digital clock, interactive monthly calendar, and quick buttons for Windows Notifications (`Win + N`) and Date & Time settings.
- **Control Center & Scroll-Volume:** Scroll the mouse wheel over the Top Bar volume icon to adjust master volume (`±4%`), or click it to open the Control Center featuring:
  - Native real-time **Master Volume Slider & Mute Toggle** (`IAudioEndpointVolume`)
  - **Display Brightness Slider** (on WMI-supported displays)
  - Quick tiles for **Wi-Fi / Network (with SSID)**, **Bluetooth**, **Windows Quick Panel (`Win + A`)**, and **Sound Output**

### Context Menus, Multi-Display & Preferences
- **Modern Dark Rounded Menu & Tooltips:** Dedicated top-level menu (`DockMenuWindow`) with macOS accent hover, pointer caret, **`Add an app icon`**, **`Add a separator`**, **`Show/Hide taskbar`**, **`Lock icon dragging`**, **`Restart dock`**, **`Run as administrator`**, **`Restart as administrator`**, **`Quit {App}`**, and optional **`End task`**.
- **4 Hover Animations + Click Pulse:** *Scale Up*, *Bounce*, *Glow & Lift*, and continuous 60/120Hz *Neighbor Wave*.
- **4-Side Positioning & Multi-Display:** Place the dock on **Bottom**, **Top**, **Left**, or **Right** across **Primary Display Only**, **Active Display Only**, or **All Displays**.
- **Smart Auto-Hide & Windows Taskbar Integration:** 4 auto-hide modes with edge-hover peek, 2-second click grace delay, **Run at Windows startup**, and **Hide default Windows taskbar** (automatically adjusting desktop work area and restoring cleanly on exit).
- **macOS-Style Two-Pane Preferences + Live Search:** Categorized sidebar (*General*, *Appearance*, *Look & Behaviour*, *Screen & Displays*, *Pinned Apps & Logos*), real-time search filter, toggle switches, custom logo pickers, and **Export / Import Preferences (`.json`)**.

---

## Future Ideas (Post-v1.0.0)
- **Per-App Audio Mixer** inside Control Center (`IAudioSessionManager2`)
- **Active Media Track Title & Cover Art** in Top Bar (via WinRT Media Session API)
- **Spotlight-style Quick App Launcher** (`Alt + Space`)
- **Icon Bounce on Window Flash/Attention**
