# DeskNotice - Desktop Notice Overlay

[简体中文](README.md) | **English**

A lightweight Windows always-on-top transparent desktop notice & reminder overlay tool built with WPF and Fluent Design. Keep prominent main titles and subtitles pinned anywhere on your screens (such as "Testing in progress", "Do not lock", or schedule reminders) with mouse click-through, multi-monitor DPI positioning, and free dragging.

## Snapshots

**Main Window & Desktop Overlay (Notice List + Style Editor + Positioning)**

![DeskNotice English Main Window & Desktop Overlay](snapshots/main-en.jpg)

**Application Settings (Theme, Language & Update Source Policy)**

![DeskNotice English Settings Page](snapshots/settings-en.jpg)

**System Tray Icon & Context Menu**

![DeskNotice English System Tray Context Menu](snapshots/tray-en.jpg)

## Key Features

### 1. Transparent Always-on-Top Overlay (Title + Subtitle)
- **Frameless & Transparent**: Fully transparent `OverlayWindow` that stays off the taskbar and out of your way.
- **Dual-Line & Multi-Line Text**: Configure a **Main Title** and optional **Subtitle** (both support multi-line text) with Left / Center / Right alignment.
- **Live Preview**: Every change to text, style, or position updates the desktop overlay in real time.

### 2. Independent Style Customization
Customize **Title Style** and **Subtitle Style** independently:
- **Font Family**: Enumerates installed system fonts with commonly used fonts pinned at the top.
- **Font Weight**: Normal, Medium, SemiBold, Bold, and ExtraBold.
- **Font Size**:
  - Main Title: `12` – `400` pt with quick size presets (`32 / 48 / 64 / 80 / 96 / 120 / 150 / 200`).
  - Subtitle: `10` – `300` pt with quick size presets (`20 / 24 / 32 / 40 / 48 / 64 / 80 / 96`).
- **Colors**: 8 built-in color swatches plus custom hex input (e.g. `#E81123`).
- **Opacity**: `10%` – `100%` slider.

### 3. Multi-Monitor & Flexible Positioning
- **Multi-Display & Per-Monitor DPI**: Detects all connected displays (primary first) and computes accurate physical pixel positions across mixed-DPI monitors.
- **3x3 Quick Snap Grid**: Snap to Top/Middle/Bottom Left/Center/Right with a default `28px` edge margin.
- **Free Dragging**: Disable "Click-Through" to drag the notice text freely across any monitor and coordinate.

### 4. Window Behavior, Theme & Localization
- **Click-Through**: Uses Win32 extended styles (`WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`) so clicks pass straight through to underlying windows; turn off to drag and reposition.
- **Always on Top & Visibility Toggle**: Synced bidirectionally with the system tray menu.
- **Fluent Appearance & Multi-Language**: Built on WPF-UI (Mica backdrop + collapsible `NavigationView` sidebar) with a dedicated Settings page supporting Light / Dark / Follow System themes and live hot-switching between Simplified Chinese (default), English, and Follow System—all bundled inside the single-file `.exe`.

### 5. History List, Tray & Self-Updating
- **Notice History List**: Closing the window minimizes to the system tray and saves non-empty notices to the list (up to 50 items, deduplicated) for one-click switching.
- **Local Persistence**: Settings auto-save with debounce to `%LocalApplicationData%\DeskNotice\config.json`.
- **Single-Instance & System Tray**: Re-launching the app activates the existing window.
- **Online & LAN Fallback Updates**: Checks GitHub Releases (with optional automatic fallback to a self-hosted LAN alternate source) and supports in-app download with self-replace restart.

## Tech Stack & Requirements

- **OS**: Windows 10 / Windows 11
- **Framework**: .NET 8.0 Windows (`RollForward=Major`)
- **UI & Architecture**:
  - WPF + WinForms (`NotifyIcon` & `Screen` enumeration)
  - [WPF-UI](https://github.com/lepoco/wpfui) (Fluent Design / Mica / `NavigationView`)
  - [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) (MVVM bindings & commands)
  - [MinVer](https://github.com/adamralph/minver) (Git-tag driven versioning)

## Build & Run

Make sure [.NET 8.0 SDK](https://dotnet.microsoft.com/download) is installed:

```bash
# Restore and run
dotnet run --project DeskNotice/DeskNotice.csproj

# Publish framework-dependent single-file executable (Lite)
dotnet publish DeskNotice/DeskNotice.csproj -c Release -r win-x64 --self-contained false

# Publish self-contained single-file executable (Standalone, no .NET runtime required)
dotnet publish DeskNotice/DeskNotice.csproj -c Release -r win-x64 --self-contained true
```

## Project Structure

```text
DeskNotice/
├── deploy/
│   ├── pocketbase-collections.json# PocketBase v0.23+ collection import schema
│   └── update-config.json         # Client update source template (GitHub + LAN fallback)
├── snapshots/
│   ├── main-zh.jpg                # Chinese main window & overlay snapshot
│   ├── main-en.jpg                # English main window & overlay snapshot
│   ├── settings-zh.jpg            # Chinese settings page snapshot
│   ├── settings-en.jpg            # English settings page snapshot
│   ├── tray-zh.jpg                # Chinese system tray menu snapshot
│   └── tray-en.jpg                # English system tray menu snapshot
├── DeskNotice/
│   ├── Assets/                    # App icons (app.ico, icon.png)
│   ├── Models/
│   │   ├── AppSettings.cs         # Global settings & history list model
│   │   └── NoticeConfig.cs        # Notice text, style, position & behavior config
│   ├── Resources/
│   │   ├── Strings.resx           # Default Simplified Chinese localization strings
│   │   └── Strings.en-US.resx     # English localization strings (bundled in single-file)
│   ├── Services/
│   │   ├── LocalizationManager.cs # Runtime .resx localization manager with hot-reload
│   │   ├── NativeMethods.cs       # Win32 click-through, physical positioning & DPI helpers
│   │   ├── ScreenHelper.cs        # Multi-monitor enumeration & display resolution
│   │   ├── SettingsService.cs     # Local JSON config persistence & sidecar defaults
│   │   ├── TrayIconService.cs     # System tray icon & localized context menu
│   │   └── UpdateService.cs       # GitHub / LAN update check & self-replace restart
│   ├── ViewModels/
│   │   └── MainViewModel.cs       # Main window view model, font enumeration & commands
│   ├── Views/
│   │   ├── MainWindow.xaml(.cs)   # Main settings window (FluentWindow + Mica)
│   │   └── OverlayWindow.xaml(.cs)# Transparent desktop overlay window
│   ├── App.xaml(.cs)              # Application lifecycle, single-instance & coordination
│   └── DeskNotice.csproj          # Project configuration & dependencies
└── DeskNotice.sln                 # Visual Studio solution
```
