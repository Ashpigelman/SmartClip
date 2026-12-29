<p align="center">
  <img src="Assets/SmartClip.png" alt="SmartClip Logo" width="128" height="128" />
</p>

<h1 align="center">SmartClip</h1>

<p align="center">
  <strong>A fast, lightweight, privacy-first clipboard manager for Windows 10 &amp; 11.</strong><br/>
  Microsoft-signed installer • Zero cloud • Zero polling • Native Win32 performance
</p>

<p align="center">
  <a href="https://get.microsoft.com/installer/download/9N7668RM1VK5">
    <img src="https://img.shields.io/badge/Download-Windows%20Installer%20(.exe)-0078D7?style=for-the-badge&logo=windows" alt="Download SmartClip Installer" />
  </a>
  <a href="https://apps.microsoft.com/detail/9N7668RM1VK5">
    <img src="https://img.shields.io/badge/Microsoft%20Store-Get%20App-0067B8?style=for-the-badge&logo=microsoft" alt="Get SmartClip from Microsoft Store" />
  </a>
  <img src="https://img.shields.io/badge/.NET-8.0%20WinForms-512BD4?style=for-the-badge&logo=dotnet" alt=".NET 8" />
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
- **Type Clipboard (Simulate Keystrokes):**
  - Type clipboard text directly into paste-blocked fields, RDP/VMs without shared clipboard, or legacy portals via **`Alt+X`** (customizable) or **`Ctrl+T`** / Right-Click → **Type** on any text item.
  - Uses native `SendInput` (`KEYEVENTF_UNICODE`, full Unicode & emoji surrogate pairs) with adjustable character delay (`0–100 ms`, default `15 ms`) and configurable newline behavior (`Shift + Enter` default, `Enter`, or `Ignore`).
  - **Built-in Safety:** 300 ms focus-return delay & target window verification, instant **`Esc`** & **focus-loss** emergency stop, explicit confirmation for multi-line text (configurable) and texts over 500 characters, optional Hebrew/Arabic/Russian↔English wrong-layout suggestions, and automatic clipboard clearing after typing sensitive items.
  - *Note:* SmartClip never logs keystrokes or typed content. Windows UIPI prevents typing into elevated (Administrator) windows from a standard process.
- **Full Media & Multi-Language Support:** Captures **Text** (with automatic RTL/LTR rendering for Hebrew, Arabic, and mixed scripts), **Images / Screenshots** (saved locally as PNG with resolution metadata), and **Files** (`FileDropList`).
- **4 Clean Themes + Optional Search Bar:** Switch instantly between **Classic — Light**, **Classic — Dark**, **Modern — Dark**, and **Modern — Light** (with matching dark/light context menus), and freely toggle the popup search bar on or off for **any** theme in Settings.
- **Copy-First or Auto-Paste:** Selecting an item copies it to the clipboard by default — toggle **Auto-Paste on Selection** in one click from the System Tray or Settings whenever you prefer instant `Ctrl+V`.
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
| Type Latest Clipboard | `Alt+X` *(customizable in Settings → Type Clipboard)* |
| Type Selected Text Item | `Ctrl+T` *(or Right-Click → Type)* |
| Emergency Stop Typing | `Esc` *(or switch windows)* |
| Copy / Paste Selected Item | `Enter` or `Left-Click` |
| Instant Select (Items 1–9) | `1` – `9` |
| Paste Trimmed Plain Text | `Shift + Click` *(or Right-Click → Paste Trimmed)* |
| Pin / Unpin (Static) | `Ctrl+P` *(or Right-Click → Add to Static)* |
| Delete Item | `Del` *(or Right-Click → Delete)* |
| Close Popup | `Esc` |

---

## Download & Install

### Option 1 — Direct Signed Installer (Recommended)
Download and run the official Microsoft-signed `.exe` installer (passes Windows Smart App Control & includes automatic updates, without opening the Store app):

- **[Download SmartClip Installer (.exe)](https://get.microsoft.com/installer/download/9N7668RM1VK5)**
- Or view on the **[Microsoft Store](https://apps.microsoft.com/detail/9N7668RM1VK5)**

### Option 2 — Install via WinGet
```powershell
winget install 9N7668RM1VK5
```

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
  -o .\release-1.1.0
```

---

## Changelog

See **[CHANGELOG.md](CHANGELOG.md)** for a full version-by-version breakdown of features and updates (`v1.0.0`, `v1.1.0`, etc.).

---

## Author & Contact

**© Alexey Shpigelman**  
Contact: [ashpigelman@gmail.com](mailto:ashpigelman@gmail.com)
