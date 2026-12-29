# Changelog

## v1.1.0
- **Type Clipboard (`Alt+X` / `Ctrl+T`):** Simulate real keystrokes for paste-blocked fields, RDP, and legacy portals (`KEYEVENTF_UNICODE`, full Unicode & emoji).
- **Safety Guards:** 300ms focus check, instant `Esc` & focus-loss stop, multi-line & >500-char confirmation, UIPI check, and auto-clear for sensitive clips.
- **Multi-Language & RTL:** Wrong-layout fix suggestions (English ↔ Hebrew, Arabic, Russian) + automatic RTL/LTR rendering in popup.
- **Optional Search Bar:** Toggle search bar on/off for both **Classic** and **Modern** themes in Settings.
- **Copy-First Default:** Clicking a clip copies without auto-pasting by default (1-click **Auto-Paste** toggle in Tray & Settings).
- **Hotkey Validation:** Prevents assigning the same shortcut to Popup and Type Clipboard.

---

## v1.0.0
- **4-Section Popup:** Current Clipboard (bold), Recent History (+ `More...`), Static Items (with Alias & ordering + `More...`), and App Shortcuts.
- **Full Media Support:** Text, Images / Screenshots (PNG), and Files.
- **4 Themes & Placement:** Classic (Light/Dark), Modern (Dark/Light), themed menus, and 3 popup positions.
- **Profiles & Backup:** Isolated profiles with `.smartclip` Export / Import.
- **Privacy & Win32:** Zero-polling clipboard listener, password-manager exclusion, Pause toggle, single-instance `Mutex`, and optional Windows startup.
- **Distribution:** Microsoft Store / signed installer (`9N7668RM1VK5`), WinGet, and automated GitHub Releases.
