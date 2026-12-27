<p align="center">
  <img src="Assets/SmartClip.png" alt="SmartClip Logo" width="128" height="128" />
</p>

<h1 align="center">SmartClip</h1>

<p align="center">
  <strong>A fast, lightweight, privacy-first clipboard manager for Windows 11.</strong><br/>
  Single portable <code>.exe</code> • Zero cloud • Zero polling • Native Win32 performance
</p>

<p align="center">
  <a href="https://get.microsoft.com/installer/download/9N7668RM1VK5">
    <img src="https://img.shields.io/badge/Download-Windows%20Installer%20(.exe)-0078D7?style=for-the-badge&logo=windows" alt="Download SmartClip Installer" />
  </a>
  <a href="https://apps.microsoft.com/detail/9N7668RM1VK5">
    <img src="https://img.shields.io/badge/Microsoft%20Store-Get%20App-0067B8?style=for-the-badge&logo=microsoft" alt="Get SmartClip from Microsoft Store" />
  </a>
  <img src="https://img.shields.io/badge/.NET-8.0%20WinForms-512BD4?style=for-the-badge&logo=dotnet" alt=".NET 8" />
  <img src="https://img.shields.io/badge/Platform-Windows%2011%20x64-0078D7?style=for-the-badge" alt="Windows 11 x64" />
</p>

---

## Overview

**SmartClip** keeps your recent text, screenshots, and files within instant reach. Save reusable static snippets, add quick-launch app shortcuts, and separate work from personal use with isolated profiles — all stored locally on your machine.

<p align="center">
  <img src="Assets/themes-showcase.jpg" alt="SmartClip — 4 Themes Showcase" width="100%" />
</p>

---

## Key Features

- **Instant 4-Section Floating Popup:**
  1. **Current Clipboard** (bold at the top — always know what is active right now)
  2. **Recent History** (top 7 items + `More... ▸` overflow menu, with source app icons & content badges)
  3. **Static Items** (permanent reusable texts, images, and files with custom `Alias` & manual ordering + `More... ▸`)
  4. **App Shortcuts** (quick-launch your favorite apps like Git Bash, VS Code, or Terminal right from the bottom of the popup)
- **Full Media Support:** Captures **Text**, **Images / Screenshots** (saved locally as PNG with resolution metadata), and **Files** (`FileDropList`).
- **4 Clean Themes:** Switch instantly between **Classic — Light**, **Classic — Dark**, **Modern — Dark** (with live search), and **Modern — Light** — including matching dark/light context menus.
- **Flexible Placement:** Open the popup **Near Mouse Cursor**, **Center of Screen**, or **Bottom-Right (Near Tray)**.
- **Isolated Profiles + Backup:** Create separate profiles (e.g., *Work*, *Personal*, *Dev*), switch in one click from the System Tray, and **Export / Import** complete profiles as `.smartclip` archives.
- **Privacy & Security First:**
  - Automatically skips sensitive clipboard formats (`ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory=0`, `Clipboard Viewer Ignore`) used by password managers (1Password, Bitwarden, KeePass, etc.).
  - One-click **Pause Clipboard Recording** (indicated by an orange dot on the tray icon).
  - 100% local storage under `%LocalAppData%\SmartClip` — no telemetry, no cloud sync.
- **Zero-Polling Win32 Architecture:** Uses native `AddClipboardFormatListener` (`WM_CLIPBOARDUPDATE`), `RegisterHotKey` (`WM_HOTKEY`), single-instance `Mutex`, and optional `HKCU\...\Run` startup with `--minimized` (no Admin rights required).

---

## Keyboard Shortcuts

| Action | Shortcut |
|---|---|
| Open Clipboard Popup | `Alt+Z` *(customizable in Settings)* |
| Paste Selected Item | `Enter` or `Left-Click` |
| Instant Paste (Items 1–9) | `1` – `9` |
| Paste Trimmed Plain Text | `Shift + Click` *(or Right-Click → Paste Trimmed)* |
| Pin / Unpin (Static) | `Ctrl+P` *(or Right-Click → Add to Static)* |
| Delete Item | `Del` *(or Right-Click → Delete)* |
| Close Popup | `Esc` |

---

## Download & Install

### Option 1 — Direct Signed Installer (Recommended)
Download and run the official Microsoft-signed `.exe` installer (passes Windows 11 Smart App Control & includes automatic updates, without opening the Store app):

- **[Download SmartClip Installer (.exe)](https://get.microsoft.com/installer/download/9N7668RM1VK5)**
- Or view on the **[Microsoft Store](https://apps.microsoft.com/detail/9N7668RM1VK5)**

### Option 2 — Install via WinGet
```powershell
winget install 9N7668RM1VK5
```

### Option 3 — Portable `.exe` (GitHub Releases)
1. Go to the **[Releases](https://github.com/Ashpigelman/SmartClip/releases)** page and download **`SmartClip.exe`** (`win-x64`).
2. Place `SmartClip.exe` anywhere and double-click to run — no installation or `.NET` runtime required. *(Note: the portable build is unsigned; if Windows 11 Smart App Control is enabled on your PC, use Option 1 or 2 above.)*

### Startup Tip
Right-click the SmartClip tray icon → **Start with Windows** to launch minimized on boot.

---

## Build From Source

**Prerequisites:** [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```powershell
# Run in development mode
dotnet run

# Publish single-file self-contained win-x64 executable
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o .\release-1.0.0
```

---

## Author & Contact

**© Alexey Shpigelman**  
Contact: [ashpigelman@gmail.com](mailto:ashpigelman@gmail.com)
