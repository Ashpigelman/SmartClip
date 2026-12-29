using System.Drawing.Drawing2D;
using System.Reflection;
using SmartClip.Features.TypeClipboard;
using SmartClip.Models;
using SmartClip.Native;
using SmartClip.Services;
using SmartClip.UI;

namespace SmartClip;

internal sealed class SmartClipAppContext : ApplicationContext
{
    private readonly StorageService _storage;
    private readonly ClipboardService _clipboard;
    private readonly TypeClipboardService _typeService;
    private readonly MessageWindow _messageWindow;
    private readonly QuickPopupForm _popupForm;
    private readonly NotifyIcon _trayIcon;
    private readonly Icon _appIcon;
    private readonly Icon _pausedIcon;

    private readonly ToolStripMenuItem _miOpen;
    private readonly ToolStripMenuItem _miPause;
    private readonly ToolStripMenuItem _miAddStatic;
    private readonly ToolStripMenuItem _miKillStatic;
    private readonly ToolStripMenuItem _miProfiles;
    private readonly ToolStripMenuItem _miThemeClassicLight;
    private readonly ToolStripMenuItem _miThemeClassicDark;
    private readonly ToolStripMenuItem _miThemeModernDark;
    private readonly ToolStripMenuItem _miThemeModernLight;
    private readonly ToolStripMenuItem _miPosCursor;
    private readonly ToolStripMenuItem _miPosCenter;
    private readonly ToolStripMenuItem _miPosTray;
    private readonly ToolStripMenuItem _miAutoPaste;
    private readonly ToolStripMenuItem _miStartup;

    private bool _disposed;

    public SmartClipAppContext(bool startMinimized)
    {
        _storage = new StorageService();
        _clipboard = new ClipboardService();
        _typeService = new TypeClipboardService();
        _messageWindow = new MessageWindow();
        _popupForm = new QuickPopupForm(_storage, _clipboard, _typeService, ShowBalloon);
        _appIcon = LoadEmbeddedAppIcon();
        _pausedIcon = CreatePausedIcon(_appIcon);

        var menu = new ContextMenuStrip();

        _miOpen = new ToolStripMenuItem(GetOpenMenuText(), null, (_, _) => ShowPopup())
        {
            Font = new Font(menu.Font, FontStyle.Bold)
        };

        _miPause = new ToolStripMenuItem(GetPauseMenuText(), null, (_, _) => TogglePause())
        {
            Checked = _storage.Settings.IsPaused
        };

        // Add Static / Kill Static submenus
        _miAddStatic = new ToolStripMenuItem("Add Static");
        _miKillStatic = new ToolStripMenuItem("Kill Static");

        // Profiles submenu
        _miProfiles = new ToolStripMenuItem("Profile");

        // Theme submenu
        var miTheme = new ToolStripMenuItem("Popup Theme");
        _miThemeClassicLight = new ToolStripMenuItem("Classic — Light", null, (_, _) => SetTheme(PopupTheme.ClassicLight));
        _miThemeClassicDark = new ToolStripMenuItem("Classic — Dark", null, (_, _) => SetTheme(PopupTheme.ClassicDark));
        _miThemeModernDark = new ToolStripMenuItem("Modern — Dark", null, (_, _) => SetTheme(PopupTheme.ModernDark));
        _miThemeModernLight = new ToolStripMenuItem("Modern — Light", null, (_, _) => SetTheme(PopupTheme.ModernLight));
        miTheme.DropDownItems.AddRange([_miThemeClassicLight, _miThemeClassicDark, new ToolStripSeparator(), _miThemeModernDark, _miThemeModernLight]);

        // Position submenu
        var miPosition = new ToolStripMenuItem("Popup Position");
        _miPosCursor = new ToolStripMenuItem("Near Mouse Cursor", null, (_, _) => SetPosition(PopupPosition.NearCursor));
        _miPosCenter = new ToolStripMenuItem("Center of Screen", null, (_, _) => SetPosition(PopupPosition.CenterScreen));
        _miPosTray = new ToolStripMenuItem("Bottom-Right (Near Tray)", null, (_, _) => SetPosition(PopupPosition.BottomRightTray));
        miPosition.DropDownItems.AddRange([_miPosCursor, _miPosCenter, _miPosTray]);

        var miClear = new ToolStripMenuItem("Clear Recent History", null, (_, _) => _storage.ClearRecentHistory());

        _miAutoPaste = new ToolStripMenuItem("Auto-Paste on Selection", null, (_, _) => ToggleAutoPaste())
        {
            Checked = _storage.Settings.AutoPaste
        };

        _miStartup = new ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleStartup())
        {
            Checked = _storage.Settings.StartWithWindows
        };

        var miSettings = new ToolStripMenuItem("Settings...", null, (_, _) => OpenSettings(0));
        var miAbout = new ToolStripMenuItem("About...", null, (_, _) => OpenAbout());
        var miHelp = new ToolStripMenuItem("Help", null, (_, _) => OpenHelp());
        var miExit = new ToolStripMenuItem("Exit", null, (_, _) => ExitThread());

        menu.Items.AddRange([
            _miOpen,
            _miPause,
            new ToolStripSeparator(),
            _miAddStatic,
            _miKillStatic,
            new ToolStripSeparator(),
            _miProfiles,
            miTheme,
            miPosition,
            new ToolStripSeparator(),
            miClear,
            _miAutoPaste,
            _miStartup,
            miSettings,
            miAbout,
            miHelp,
            new ToolStripSeparator(),
            miExit
        ]);

        menu.Opening += (_, _) => RefreshDynamicMenus();

        _trayIcon = new NotifyIcon
        {
            Icon = _storage.Settings.IsPaused ? _pausedIcon : _appIcon,
            Text = GetTrayTooltipText(),
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowPopup();
        };

        RefreshDynamicMenus();

        _messageWindow.ClipboardUpdated += OnClipboardUpdated;
        _messageWindow.HotkeyPressed += (_, _) => ShowPopup();
        _messageWindow.TypeHotkeyPressed += (_, _) => TriggerTypeLatest();

        if (!_storage.Settings.IsPaused)
        {
            _messageWindow.StartClipboardListener();
        }

        bool hotkeyOk = _messageWindow.RegisterGlobalHotkey(
            _storage.Settings.HotkeyModifiers,
            _storage.Settings.HotkeyKey);

        bool typeHotkeyOk = _messageWindow.RegisterTypeHotkey(
            _storage.Settings.TypeHotkeyModifiers,
            _storage.Settings.TypeHotkeyKey);

        if (!hotkeyOk)
        {
            ShowBalloon($"Could not register {_storage.Settings.FormatHotkey()}. Choose another shortcut in Settings.", ToolTipIcon.Warning);
        }
        else if (!typeHotkeyOk)
        {
            ShowBalloon($"Could not register Type shortcut {_storage.Settings.FormatTypeHotkey()}. Change it in Settings → Type Clipboard.", ToolTipIcon.Warning);
        }
        else if (!startMinimized)
        {
            ShowBalloon($"Press {_storage.Settings.FormatHotkey()} for history or {_storage.Settings.FormatTypeHotkey()} to type clipboard.", ToolTipIcon.Info);
        }
    }

    private void ShowBalloon(string message, ToolTipIcon icon)
    {
        if (_disposed)
            return;

        _trayIcon.ShowBalloonTip(3500, "SmartClip", message, icon);
    }

    private void TriggerTypeLatest()
    {
        IntPtr targetHwnd = NativeMethods.GetForegroundWindow();

        string textToType;
        bool isSensitive = false;

        if (_clipboard.TryReadLiveTextForTyping(out string liveText, out bool sensitive))
        {
            textToType = liveText;
            isSensitive = sensitive;
        }
        else
        {
            ClipItem? latestText = _storage.GetRecentItems().FirstOrDefault(i => i.Type == ClipItemType.Text && !string.IsNullOrEmpty(i.TextContent));
            if (latestText is null)
            {
                ShowBalloon("No text available in clipboard or history to type.", ToolTipIcon.Info);
                return;
            }
            textToType = latestText.TextContent;
        }

        _ = _typeService.TypeTextAsync(
            textToType,
            targetHwnd,
            _storage.Settings,
            isSensitive,
            ShowBalloon,
            clearClipboardOnUiThread: () =>
            {
                if (_popupForm.IsHandleCreated)
                    _popupForm.BeginInvoke(() => _clipboard.ClearClipboardSafe());
                else
                    _clipboard.ClearClipboardSafe();
            });
    }

    private void OnClipboardUpdated(object? sender, EventArgs e)
    {
        if (_storage.Settings.IsPaused)
            return;

        ClipItem? item = _clipboard.TryCaptureCurrentClip(_storage);
        if (item is not null)
        {
            _storage.AddClip(item);
        }
    }

    private void ShowPopup()
    {
        if (_popupForm.Visible)
        {
            _popupForm.Hide();
            return;
        }

        IntPtr previousWindow = NativeMethods.GetForegroundWindow();
        _popupForm.ShowPopup(previousWindow);
    }

    private void RefreshDynamicMenus()
    {
        // 1. Theme & Position checks
        _miThemeClassicLight.Checked = _storage.Settings.Theme == PopupTheme.ClassicLight;
        _miThemeClassicDark.Checked = _storage.Settings.Theme == PopupTheme.ClassicDark;
        _miThemeModernDark.Checked = _storage.Settings.Theme == PopupTheme.ModernDark;
        _miThemeModernLight.Checked = _storage.Settings.Theme == PopupTheme.ModernLight;

        _miPosCursor.Checked = _storage.Settings.PopupPosition == PopupPosition.NearCursor;
        _miPosCenter.Checked = _storage.Settings.PopupPosition == PopupPosition.CenterScreen;
        _miPosTray.Checked = _storage.Settings.PopupPosition == PopupPosition.BottomRightTray;

        _miAutoPaste.Checked = _storage.Settings.AutoPaste;
        _miStartup.Checked = _storage.Settings.StartWithWindows;
        _miPause.Checked = _storage.Settings.IsPaused;
        _miPause.Text = GetPauseMenuText();
        _miOpen.Text = GetOpenMenuText();
        _trayIcon.Text = GetTrayTooltipText();

        // 2. Add Static submenu (from recent unpinned items)
        _miAddStatic.DropDownItems.Clear();
        var recent = _storage.GetRecentItems().Take(20).ToList();
        if (recent.Count == 0)
        {
            _miAddStatic.DropDownItems.Add(new ToolStripMenuItem("(No recent clips)") { Enabled = false });
        }
        else
        {
            foreach (ClipItem item in recent)
            {
                string id = item.Id;
                Bitmap? icon = _clipboard.GetAppIcon(item.SourceProcessPath);
                var sub = new ToolStripMenuItem(TruncateMenuLabel(item.DisplayText), icon, (_, _) => _storage.SetPin(id, true));
                _miAddStatic.DropDownItems.Add(sub);
            }
        }

        // 3. Kill Static submenu (delete static items)
        _miKillStatic.DropDownItems.Clear();
        var pinned = _storage.GetPinnedItems().ToList();
        if (pinned.Count == 0)
        {
            _miKillStatic.DropDownItems.Add(new ToolStripMenuItem("(No static items)") { Enabled = false });
        }
        else
        {
            foreach (ClipItem item in pinned)
            {
                string id = item.Id;
                Bitmap? icon = _clipboard.GetAppIcon(item.SourceProcessPath);
                var sub = new ToolStripMenuItem(TruncateMenuLabel(item.DisplayText), icon, (_, _) => _storage.RemoveItem(id));
                _miKillStatic.DropDownItems.Add(sub);
            }
            _miKillStatic.DropDownItems.Add(new ToolStripSeparator());
            _miKillStatic.DropDownItems.Add(new ToolStripMenuItem("Kill All Static...", null, (_, _) =>
            {
                if (MessageBox.Show("Delete all Static items in the active profile?", "SmartClip",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    _storage.KillAllStatic();
                }
            }));
        }

        // 4. Profiles submenu
        _miProfiles.Text = $"Profile ({_storage.ActiveProfile.Name})";
        _miProfiles.DropDownItems.Clear();
        foreach (ProfileInfo profile in _storage.Settings.Profiles)
        {
            string pid = profile.Id;
            var mi = new ToolStripMenuItem(profile.Name, null, (_, _) =>
            {
                _storage.SwitchProfile(pid);
                _trayIcon.Text = GetTrayTooltipText();
            })
            {
                Checked = pid == _storage.Settings.ActiveProfileId
            };
            _miProfiles.DropDownItems.Add(mi);
        }
        _miProfiles.DropDownItems.Add(new ToolStripSeparator());
        _miProfiles.DropDownItems.Add(new ToolStripMenuItem("Manage Profiles...", null, (_, _) => OpenSettings(initialTabIndex: 4)));

        if (_trayIcon.ContextMenuStrip is not null)
        {
            MenuThemeHelper.ApplyTo(_trayIcon.ContextMenuStrip, _storage.Settings.Theme);
        }
    }

    private void TogglePause()
    {
        var s = _storage.Settings.Clone();
        s.IsPaused = !s.IsPaused;
        _miPause.Checked = s.IsPaused;

        if (s.IsPaused)
            _messageWindow.StopClipboardListener();
        else
            _messageWindow.StartClipboardListener();

        _trayIcon.Icon = s.IsPaused ? _pausedIcon : _appIcon;
        _miPause.Text = s.IsPaused ? "Resume Clipboard Recording (Paused)" : "Pause Clipboard Recording";
        _trayIcon.Text = GetTrayTooltipText();
        _storage.SaveSettings(s);
    }

    private void SetTheme(PopupTheme theme)
    {
        var s = _storage.Settings.Clone();
        s.Theme = theme;
        // Reset explicit SearchBar override when switching theme preset from tray so Modern=ON, Classic=OFF by default
        s.ShowSearchBar = null;
        _storage.SaveSettings(s);
    }

    private void SetPosition(PopupPosition position)
    {
        var s = _storage.Settings.Clone();
        s.PopupPosition = position;
        _storage.SaveSettings(s);
    }

    private void ToggleAutoPaste()
    {
        var s = _storage.Settings.Clone();
        s.AutoPaste = !s.AutoPaste;
        _storage.SaveSettings(s);
        _miAutoPaste.Checked = s.AutoPaste;
    }

    private void ToggleStartup()
    {
        var s = _storage.Settings.Clone();
        s.StartWithWindows = !s.StartWithWindows;
        _storage.SaveSettings(s);
        _miStartup.Checked = s.StartWithWindows;
    }

    private void OpenHelp()
    {
        using var dlg = new HelpForm(_appIcon, _storage.Settings.FormatHotkey(), _storage.Settings.FormatTypeHotkey(), _storage.Settings.Theme);
        dlg.ShowDialog();
    }

    private void OpenAbout()
    {
        using var dlg = new AboutForm(_appIcon, _storage.Settings.Theme);
        dlg.ShowDialog();
    }

    private void OpenSettings(int initialTabIndex)
    {
        // Temporarily unregister all global hotkeys so pressing existing shortcuts
        // inside Settings records cleanly instead of triggering popup/typing
        _messageWindow.UnregisterAllHotkeys();
        try
        {
            using var dialog = new SettingsForm(_storage, _clipboard, initialTabIndex, _appIcon);
            if (dialog.ShowDialog() != DialogResult.OK)
            {
                RefreshDynamicMenus();
                return;
            }

            AppSettings updated = dialog.UpdatedSettings;
            _storage.SaveSettings(updated);
            RefreshDynamicMenus();
        }
        finally
        {
            var active = _storage.Settings;
            bool okPopup = _messageWindow.RegisterGlobalHotkey(active.HotkeyModifiers, active.HotkeyKey);
            bool okType = _messageWindow.RegisterTypeHotkey(active.TypeHotkeyModifiers, active.TypeHotkeyKey);

            if (!okPopup)
            {
                MessageBox.Show(
                    $"Could not register popup hotkey {active.FormatHotkey()}.\nAnother application may already be using it.",
                    "SmartClip",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            if (!okType)
            {
                MessageBox.Show(
                    $"Could not register Type Clipboard hotkey {active.FormatTypeHotkey()}.\nAnother application may already be using it.",
                    "SmartClip",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
    }

    private string GetOpenMenuText() => $"Open History ({_storage.Settings.FormatHotkey()})";
    private string GetPauseMenuText() => _storage.Settings.IsPaused
        ? "Resume Clipboard Recording (Paused)"
        : "Pause Clipboard Recording";

    private string GetTrayTooltipText()
    {
        string pausedSuffix = _storage.Settings.IsPaused ? " [PAUSED]" : string.Empty;
        string profileSuffix = _storage.Settings.Profiles.Count > 1
            ? $" [{_storage.ActiveProfile.Name}]"
            : string.Empty;
        string full = $"SmartClip{profileSuffix}{pausedSuffix} ({_storage.Settings.FormatHotkey()})";
        return full.Length <= 63 ? full : full[..63];
    }

    private static string TruncateMenuLabel(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "(Empty)";
        string clean = text.Replace("&", "&&");
        return clean.Length <= 55 ? clean : clean[..55] + "…";
    }

    private static Icon LoadEmbeddedAppIcon()
    {
        try
        {
            using Stream? stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("SmartClip.Assets.SmartClip.ico");
            if (stream is not null)
            {
                return new Icon(stream);
            }
        }
        catch
        {
            // Fallback to system icon if resource missing
        }

        return (Icon)SystemIcons.Application.Clone();
    }

    private static Icon CreatePausedIcon(Icon baseIcon)
    {
        using var bmp = new Bitmap(32, 32);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            g.DrawIcon(baseIcon, new Rectangle(0, 0, 32, 32));

            // Small amber indicator dot in bottom-right corner when paused
            using var dotBrush = new SolidBrush(Color.FromArgb(245, 158, 11));
            using var borderPen = new Pen(Color.White, 2f);
            g.FillEllipse(dotBrush, 19, 19, 11, 11);
            g.DrawEllipse(borderPen, 19, 19, 11, 11);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using Icon temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    protected override void ExitThreadCore()
    {
        Cleanup();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Cleanup();
        }
        base.Dispose(disposing);
    }

    private void Cleanup()
    {
        if (_disposed)
            return;

        _disposed = true;
        _messageWindow.Dispose();
        _popupForm.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _appIcon.Dispose();
        _pausedIcon.Dispose();
        _clipboard.Dispose();
    }
}
