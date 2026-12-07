# OurDock — Release Notes & Roadmap

## v0.1.0 (Current Prototype)

### Implemented Features

#### Core Dock & Window Management
- **Floating Glassmorphic Dock:** Borderless, translucent rounded pill dock that stays out of `Alt+Tab` (`WS_EX_TOOLWINDOW`) and avoids stealing window focus (`WS_EX_NOACTIVATE`).
- **Single-Instance Guard & Crash Logging:** Ensures only one instance of OurDock runs at a time (`Mutex`) and logs unhandled exceptions to `%AppData%\OurDock\crash.log`.
- **Pinned & Running Apps Sync:** Displays pinned apps on the left and active/running unpinned windows on the right, with running and active-focus indicator dots.
- **Click-to-Toggle & Launch:** Click a pinned app to launch it, or click a running app to focus/restore/minimize its window.
- **Friendly App Names:** Resolves human-readable names (e.g., *Google Chrome*, *Microsoft Excel*, *Visual Studio Code*) from executable metadata (`FileVersionInfo`) and `.lnk` shortcuts.
- **Drag & Drop Pinning:** Drag `.exe` or `.lnk` files directly onto the dock to pin them.

#### Navigation, Branding & Context Menu
- **Windows Start Menu Button:** Optional Start button positioned before File Explorer that opens the native Windows Start Menu.
- **Custom Logos & Icons:** Supports custom images (`.png`, `.jpg`, `.ico`, `.bmp`) for:
  - OurDock System Tray & App icon (automatically clipped to rounded transparent corners)
  - Windows Start button icon
  - Individual pinned app icons
- **Custom Dark Rounded Menu (`DockMenuWindow`):** Dedicated top-level menu window for Dock and System Tray right-clicks that cleanly dismisses on outside clicks or `Esc`, featuring:
  - App name launch action, **Pin to Dock / Unpin from Dock**, **Quit {App}**, and optional **End task** (disabled by default, toggleable in Settings)
  - **OurDock Settings...** and **Exit OurDock**

#### Animations, Layout & Multi-Display
- **4 Hover Animation Styles + Click Pulse:**
  - *Scale Up* (smooth zoom)
  - *Bounce* (spring jump)
  - *Glow & Lift* (cyan highlight + lift)
  - *Neighbor Wave* (continuous 60/120Hz cursor-tracked macOS-style wave)
- **4-Side Dock Positioning:** Place the dock on **Bottom**, **Top**, **Left**, or **Right**, with automatic horizontal/vertical orientation and animation direction adjustment.
- **Multi-Display Support:** Choose between **Primary Display Only**, **Active Display Only (Follow Cursor)**, or **All Displays**.
- **Smart Auto-Hide:** 4 modes (*Never*, *Hide on Fullscreen*, *Hide on Fullscreen or Maximized*, *Always Auto-Hide*) with screen-edge hover peek and a **2-second grace delay** after clicking an app.
- **Live Settings UI:** Real-time sliders for **Icon Size** (`20–64 px`), **Background Opacity** (`25–100%`), and **Edge Offset** (`0–28 px`), plus pinned app reordering (`Up`/`Down`/`Remove`), saved to `%AppData%\OurDock\config.json`.

---

## Upcoming Roadmap (Planned Features)

1. **Live Window Preview (`DwmRegisterThumbnail`):** Show live thumbnail previews when hovering over running app icons, including support for switching between multiple windows of the same app.
2. **Native Windows 11 Blur / Acrylic Backdrop:** Apply real OS-level blur/acrylic behind the dock pill via DWM / Composition attributes.
3. **Drag-to-Reorder on Dock:** Reorder pinned icons directly by dragging them left/right (or up/down) on the dock bar.
4. **Top Menu Bar (Optional):** Lightweight top bar featuring clock, media playback controls, and system indicators.
5. **Start with Windows & Taskbar Integration:** One-click *"Run at Windows Startup"* toggle in Settings, plus optional auto-hide/toggle for the default Windows taskbar.
6. **Notification Badges & Progress Bars:** Display unread count badges or taskbar progress indicators on dock icons.
