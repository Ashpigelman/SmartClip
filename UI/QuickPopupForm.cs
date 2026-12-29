using SmartClip.Features.TypeClipboard;
using SmartClip.Models;
using SmartClip.Native;
using SmartClip.Services;

namespace SmartClip.UI;

/// <summary>
/// 4-section floating popup:
///   1. Current / Latest Clipboard Item (Bold)
///   2. Recent History (up to 7 items + "More... ▸")
///   3. Static Items (up to 7 items + "More... ▸")
///   4. App Shortcuts (bottom section, shown when configured)
/// Supports Classic (Light/Dark) and Modern (Dark/Light) themes, 1-9 quick keys,
/// Shift+Click trimmed plain-text paste, and static item aliases.
/// </summary>
internal sealed class QuickPopupForm : Form
{
    private const int SectionVisibleLimit = 7;

    private enum RowKind
    {
        CurrentClip,
        Clip,
        MoreRecent,
        MoreStatic,
        Shortcut,
        Divider
    }

    private sealed record RowEntry(
        RowKind Kind,
        ClipItem? Clip = null,
        AppShortcut? Shortcut = null,
        int QuickNumber = 0,
        List<ClipItem>? OverflowItems = null);

    private readonly StorageService _storage;
    private readonly ClipboardService _clipboard;
    private readonly TypeClipboardService _typeService;
    private readonly Action<string, ToolTipIcon> _notifyBalloon;
    private readonly ListBox _listBox;
    private readonly TextBox _searchBox;
    private readonly Panel _searchContainer;
    private readonly Label _profileBadge;
    private readonly Label _footerLabel;
    private readonly ContextMenuStrip _itemContextMenu;
    private readonly ContextMenuStrip _moreContextMenu;
    private readonly ToolStripMenuItem _miPaste;
    private readonly ToolStripMenuItem _miPasteTrimmed;
    private readonly ToolStripMenuItem _miTypeText;
    private readonly ToolStripMenuItem _miCopyOnly;
    private readonly ToolStripMenuItem _miToggleStatic;
    private readonly ToolStripMenuItem _miSetAlias;
    private readonly ToolStripMenuItem _miDelete;
    private readonly ToolTip _toolTip;

    private readonly List<RowEntry> _rows = [];
    private Font _boldListFont = new("Segoe UI", 9f, FontStyle.Bold);
    private readonly Font _typeBadgeFont = new("Georgia", 9f, FontStyle.Bold);
    private readonly Font _quickNumFont = new("Segoe UI", 7.5f);
    private IntPtr _previousForegroundWindow;
    private int _hoveredIndex = -1;
    private bool _isClosing;
    private bool _isDialogOpen;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            // WS_EX_COMPOSITED eliminates child ListBox flicker completely
            cp.ExStyle |= 0x02000000;
            return cp;
        }
    }

    public QuickPopupForm(
        StorageService storage,
        ClipboardService clipboard,
        TypeClipboardService typeService,
        Action<string, ToolTipIcon> notifyBalloon)
    {
        _storage = storage;
        _clipboard = clipboard;
        _typeService = typeService;
        _notifyBalloon = notifyBalloon;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        DoubleBuffered = true;
        Padding = new Padding(1);

        _toolTip = new ToolTip
        {
            InitialDelay = 450,
            ReshowDelay = 200,
            AutoPopDelay = 6000
        };

        // Top search bar + profile badge (Modern themes)
        _searchBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 10f),
            PlaceholderText = "Search clips & shortcuts..."
        };
        _searchBox.TextChanged += (_, _) => PopulateRows(_searchBox.Text);
        _searchBox.KeyDown += OnSearchBoxKeyDown;

        _profileBadge = new Label
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            TextAlign = ContentAlignment.MiddleRight,
            Padding = new Padding(8, 0, 2, 0),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(135, 195, 255)
        };

        _searchContainer = new Panel
        {
            Dock = DockStyle.Top,
            Height = 36,
            Padding = new Padding(10, 8, 10, 8)
        };
        _searchContainer.Controls.Add(_searchBox);
        _searchContainer.Controls.Add(_profileBadge);

        // Main owner-drawn ListBox
        _listBox = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            DrawMode = DrawMode.OwnerDrawVariable,
            IntegralHeight = false
        };
        _listBox.MeasureItem += OnMeasureItem;
        _listBox.DrawItem += OnDrawItem;
        _listBox.MouseMove += OnListMouseMove;
        _listBox.MouseClick += OnListMouseClick;
        _listBox.KeyDown += OnListKeyDown;

        // Footer hint (Modern themes)
        _footerLabel = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 24,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 8f),
            Text = "Enter / 1-9: Paste  •  Shift+Click: Plain  •  Ctrl+P: Static  •  Esc: Close"
        };

        // Right-click menu for clips
        _itemContextMenu = new ContextMenuStrip();
        _miPaste = new ToolStripMenuItem("Paste", null, (_, _) => ActivateSelected(trimmedPlain: false, copyOnly: false, forcePaste: true));
        _miPasteTrimmed = new ToolStripMenuItem("Paste Trimmed (Plain Text)", null, (_, _) => ActivateSelected(trimmedPlain: true, copyOnly: false, forcePaste: true));
        _miTypeText = new ToolStripMenuItem("Type (Simulate Keys)  Ctrl+T", null, (_, _) => TypeSelected());
        _miCopyOnly = new ToolStripMenuItem("Copy Only (No Paste)", null, (_, _) => ActivateSelected(trimmedPlain: false, copyOnly: true));
        _miToggleStatic = new ToolStripMenuItem("Add to Static", null, (_, _) => ToggleStaticSelected());
        _miSetAlias = new ToolStripMenuItem("Set Alias...", null, (_, _) => EditAliasSelected());
        _miDelete = new ToolStripMenuItem("Delete", null, (_, _) => DeleteSelected());
        _itemContextMenu.Items.AddRange([
            _miPaste,
            _miPasteTrimmed,
            _miTypeText,
            _miCopyOnly,
            new ToolStripSeparator(),
            _miToggleStatic,
            _miSetAlias,
            new ToolStripSeparator(),
            _miDelete
        ]);

        // Overflow "More... ▸" submenu
        _moreContextMenu = new ContextMenuStrip();

        Controls.Add(_listBox);
        Controls.Add(_searchContainer);
        Controls.Add(_footerLabel);

        Deactivate += (_, _) =>
        {
            if (!_itemContextMenu.Visible && !_moreContextMenu.Visible && !_isDialogOpen)
                HidePopup();
        };
    }

    public void ShowPopup(IntPtr previousForegroundWindow)
    {
        _previousForegroundWindow = previousForegroundWindow;
        _isClosing = false;
        _hoveredIndex = -1;

        ApplyTheme(_storage.Settings.Theme);
        _searchBox.Text = string.Empty;
        _profileBadge.Text = _storage.Settings.Profiles.Count > 1
            ? $"[{_storage.ActiveProfile.Name}]"
            : string.Empty;

        PopulateRows(string.Empty);
        ResizeAndPosition();

        Show();
        Activate();

        if (_storage.Settings.EffectiveShowSearchBar)
        {
            _searchBox.Focus();
        }
        else
        {
            _listBox.Focus();
        }
    }

    private static bool IsModernTheme(PopupTheme theme) =>
        theme is PopupTheme.ModernDark or PopupTheme.ModernLight;

    private static bool IsDarkTheme(PopupTheme theme) =>
        theme is PopupTheme.ModernDark or PopupTheme.ClassicDark;

    private void ApplyTheme(PopupTheme theme)
    {
        bool isModern = IsModernTheme(theme);
        bool isDark = IsDarkTheme(theme);
        bool showSearch = _storage.Settings.EffectiveShowSearchBar;

        if (IsHandleCreated)
        {
            NativeMethods.ApplyWindowCorners(Handle, rounded: isModern);
        }

        MenuThemeHelper.ApplyTo(_itemContextMenu, theme);
        MenuThemeHelper.ApplyTo(_moreContextMenu, theme);

        // Search bar styling (works in both Modern and Classic when enabled)
        _searchContainer.Visible = showSearch;
        _searchContainer.BackColor = isDark
            ? (isModern ? Color.FromArgb(32, 32, 32) : Color.FromArgb(30, 30, 30))
            : (isModern ? Color.FromArgb(246, 246, 246) : Color.FromArgb(244, 244, 244));
        _searchBox.BackColor = isDark ? Color.FromArgb(45, 45, 45) : Color.White;
        _searchBox.ForeColor = isDark ? Color.FromArgb(240, 240, 240) : Color.FromArgb(24, 24, 24);
        _profileBadge.ForeColor = isDark ? Color.FromArgb(135, 195, 255) : Color.FromArgb(0, 103, 192);

        if (isModern)
        {
            BackColor = isDark ? Color.FromArgb(54, 54, 54) : Color.FromArgb(205, 205, 205);

            _listBox.BackColor = isDark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(250, 250, 250);
            _listBox.ForeColor = isDark ? Color.FromArgb(238, 238, 238) : Color.FromArgb(24, 24, 24);
            SetListFont(9.5f);

            _footerLabel.Visible = true;
            _footerLabel.BackColor = isDark ? Color.FromArgb(26, 26, 26) : Color.FromArgb(240, 240, 240);
            _footerLabel.ForeColor = isDark ? Color.FromArgb(150, 150, 150) : Color.FromArgb(110, 110, 110);
        }
        else
        {
            BackColor = isDark ? Color.FromArgb(72, 72, 72) : Color.FromArgb(140, 140, 140);
            _footerLabel.Visible = false;

            _listBox.BackColor = isDark ? Color.FromArgb(30, 30, 30) : Color.FromArgb(250, 250, 250);
            _listBox.ForeColor = isDark ? Color.FromArgb(236, 236, 236) : Color.FromArgb(20, 20, 20);
            SetListFont(9f);
        }
    }

    private void SetListFont(float size)
    {
        if (Math.Abs(_listBox.Font.Size - size) < 0.01f)
            return;

        _listBox.Font = new Font("Segoe UI", size);
        _boldListFont.Dispose();
        _boldListFont = new Font("Segoe UI", size, FontStyle.Bold);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeMethods.ApplyWindowCorners(Handle, rounded: IsModernTheme(_storage.Settings.Theme));
    }

    private void PopulateRows(string filter)
    {
        _rows.Clear();
        _listBox.BeginUpdate();
        _listBox.Items.Clear();

        var recent = _storage.GetRecentItems();
        var pinned = _storage.GetPinnedItems();
        var shortcuts = _storage.GetShortcuts();

        bool hasFilter = !string.IsNullOrWhiteSpace(filter);
        Func<ClipItem, bool> matchesClip = item =>
            !hasFilter ||
            item.DisplayText.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            item.TextContent.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            (item.SourceProcessName?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false);

        var filteredRecent = recent.Where(matchesClip).ToList();
        var filteredPinned = pinned.Where(matchesClip).ToList();
        var filteredShortcuts = shortcuts.Where(s =>
            !hasFilter ||
            s.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            s.TargetPath.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

        int quickNum = 1;
        int NextNum() => quickNum <= 9 ? quickNum++ : 0;

        // Section 1: Current / Active Clipboard Item (Bold top row)
        ClipItem? current = null;
        if (!string.IsNullOrEmpty(_storage.ActiveClipId))
        {
            current = filteredRecent.FirstOrDefault(i => i.Id == _storage.ActiveClipId)
                      ?? filteredPinned.FirstOrDefault(i => i.Id == _storage.ActiveClipId);
        }
        current ??= filteredRecent.FirstOrDefault();

        if (current is not null)
        {
            _rows.Add(new RowEntry(RowKind.CurrentClip, Clip: current, QuickNumber: NextNum()));
            _listBox.Items.Add(current.DisplayText);

            // Section 2: Previous Recent History (up to 7 items + "More... ▸")
            var olderRecent = filteredRecent.Where(i => i.Id != current.Id).ToList();
            if (olderRecent.Count > 0)
            {
                _rows.Add(new RowEntry(RowKind.Divider));
                _listBox.Items.Add("---");

                int takeCount = hasFilter ? olderRecent.Count : Math.Min(SectionVisibleLimit, olderRecent.Count);
                for (int i = 0; i < takeCount; i++)
                {
                    _rows.Add(new RowEntry(RowKind.Clip, Clip: olderRecent[i], QuickNumber: NextNum()));
                    _listBox.Items.Add(olderRecent[i].DisplayText);
                }

                if (!hasFilter && olderRecent.Count > SectionVisibleLimit)
                {
                    var overflow = olderRecent.Skip(SectionVisibleLimit).ToList();
                    _rows.Add(new RowEntry(RowKind.MoreRecent, OverflowItems: overflow));
                    _listBox.Items.Add("More...");
                }
            }
        }

        // Section 3: Static Items (up to 7 items + "More... ▸")
        if (filteredPinned.Count > 0)
        {
            if (_rows.Count > 0)
            {
                _rows.Add(new RowEntry(RowKind.Divider));
                _listBox.Items.Add("---");
            }

            int takeCount = hasFilter ? filteredPinned.Count : Math.Min(SectionVisibleLimit, filteredPinned.Count);
            for (int i = 0; i < takeCount; i++)
            {
                _rows.Add(new RowEntry(RowKind.Clip, Clip: filteredPinned[i], QuickNumber: NextNum()));
                _listBox.Items.Add(filteredPinned[i].DisplayText);
            }

            if (!hasFilter && filteredPinned.Count > SectionVisibleLimit)
            {
                var overflow = filteredPinned.Skip(SectionVisibleLimit).ToList();
                _rows.Add(new RowEntry(RowKind.MoreStatic, OverflowItems: overflow));
                _listBox.Items.Add("More...");
            }
        }

        // Section 4: App Shortcuts (shown at the bottom only when configured)
        if (filteredShortcuts.Count > 0)
        {
            if (_rows.Count > 0)
            {
                _rows.Add(new RowEntry(RowKind.Divider));
                _listBox.Items.Add("---");
            }

            foreach (AppShortcut shortcut in filteredShortcuts)
            {
                _rows.Add(new RowEntry(RowKind.Shortcut, Shortcut: shortcut, QuickNumber: NextNum()));
                _listBox.Items.Add(shortcut.Name);
            }
        }

        _listBox.EndUpdate();

        int firstSelectable = _rows.FindIndex(r => r.Kind != RowKind.Divider);
        if (firstSelectable >= 0)
        {
            _listBox.SelectedIndex = firstSelectable;
        }
    }

    private void ResizeAndPosition()
    {
        bool isModern = IsModernTheme(_storage.Settings.Theme);
        int width = isModern ? 460 : 410;
        int rowHeight = isModern ? 32 : 24;
        int dividerHeight = 9;

        int listHeight = 0;
        foreach (RowEntry row in _rows)
        {
            listHeight += row.Kind == RowKind.Divider ? dividerHeight : rowHeight;
        }

        if (_rows.Count == 0)
            listHeight = 44;

        int maxListHeight = isModern ? 560 : 520;
        listHeight = Math.Min(listHeight + 4, maxListHeight);

        int chromeHeight = 2
            + (_storage.Settings.EffectiveShowSearchBar ? _searchContainer.Height : 0)
            + (isModern ? _footerLabel.Height : 0);
        Size = new Size(width, listHeight + chromeHeight);

        Point cursor = Cursor.Position;
        Rectangle screen = Screen.FromPoint(cursor).WorkingArea;

        int x, y;
        switch (_storage.Settings.PopupPosition)
        {
            case PopupPosition.CenterScreen:
                x = screen.Left + (screen.Width - Width) / 2;
                y = screen.Top + (screen.Height - Height) / 2;
                break;

            case PopupPosition.BottomRightTray:
                x = screen.Right - Width - 12;
                y = screen.Bottom - Height - 12;
                break;

            case PopupPosition.NearCursor:
            default:
                x = cursor.X + 4;
                y = cursor.Y + 4;
                if (x + Width > screen.Right)
                    x = Math.Max(screen.Left, screen.Right - Width - 4);
                if (y + Height > screen.Bottom)
                    y = Math.Max(screen.Top, cursor.Y - Height - 4);
                break;
        }

        Location = new Point(x, y);
    }

    private void OnMeasureItem(object? sender, MeasureItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _rows.Count)
            return;

        if (_rows[e.Index].Kind == RowKind.Divider)
        {
            e.ItemHeight = 9;
            return;
        }

        e.ItemHeight = IsModernTheme(_storage.Settings.Theme) ? 32 : 24;
    }

    private void OnDrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _rows.Count)
        {
            if (_rows.Count == 0 && e.Bounds.Height > 0)
            {
                using var bg = new SolidBrush(_listBox.BackColor);
                e.Graphics.FillRectangle(bg, e.Bounds);
                TextRenderer.DrawText(
                    e.Graphics,
                    "Clipboard history is empty",
                    _listBox.Font,
                    e.Bounds,
                    Color.Gray,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            return;
        }

        bool isModern = IsModernTheme(_storage.Settings.Theme);
        bool isDark = IsDarkTheme(_storage.Settings.Theme);
        RowEntry row = _rows[e.Index];

        if (row.Kind == RowKind.Divider)
        {
            using var bg = new SolidBrush(_listBox.BackColor);
            e.Graphics.FillRectangle(bg, e.Bounds);

            Color lineColor = isDark ? Color.FromArgb(65, 65, 65) : Color.FromArgb(195, 195, 195);
            int midY = e.Bounds.Top + (e.Bounds.Height / 2);
            using var pen = new Pen(lineColor, 1);
            e.Graphics.DrawLine(pen, e.Bounds.Left + 6, midY, e.Bounds.Right - 6, midY);
            return;
        }

        bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        bool isHovered = e.Index == _hoveredIndex && !isSelected;

        Color backColor;
        Color textColor;
        Color mutedColor;

        if (isDark)
        {
            backColor = isSelected
                ? (isModern ? Color.FromArgb(0, 103, 192) : Color.FromArgb(0, 120, 215))
                : isHovered
                    ? Color.FromArgb(46, 46, 46)
                    : (isModern ? Color.FromArgb(32, 32, 32) : Color.FromArgb(30, 30, 30));
            textColor = Color.FromArgb(242, 242, 242);
            mutedColor = isSelected ? Color.FromArgb(215, 235, 255) : Color.FromArgb(140, 140, 140);
        }
        else
        {
            backColor = isSelected
                ? (isModern ? Color.FromArgb(0, 103, 192) : Color.FromArgb(0, 120, 215))
                : isHovered
                    ? Color.FromArgb(234, 234, 234)
                    : Color.FromArgb(250, 250, 250);
            textColor = isSelected ? Color.White : Color.FromArgb(20, 20, 20);
            mutedColor = isSelected ? Color.FromArgb(220, 238, 255) : Color.FromArgb(130, 130, 130);
        }

        using (var bgBrush = new SolidBrush(backColor))
        {
            e.Graphics.FillRectangle(bgBrush, e.Bounds);
        }

        int x = e.Bounds.Left + (isModern ? 10 : 6);
        int centerY = e.Bounds.Top + (e.Bounds.Height / 2);

        // "More... ▸" overflow row
        if (row.Kind is RowKind.MoreRecent or RowKind.MoreStatic)
        {
            int count = row.OverflowItems?.Count ?? 0;
            var labelRect = new Rectangle(x + 22, e.Bounds.Top, Math.Max(10, e.Bounds.Width - 52), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                $"More... ({count})",
                _listBox.Font,
                labelRect,
                isSelected ? textColor : mutedColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            var arrowRect = new Rectangle(e.Bounds.Right - 22, e.Bounds.Top, 16, e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                "▸",
                _listBox.Font,
                arrowRect,
                isSelected ? textColor : mutedColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        // App Shortcut row
        if (row.Kind == RowKind.Shortcut)
        {
            AppShortcut sc = row.Shortcut!;
            Bitmap? appIcon = _clipboard.GetAppIcon(sc.TargetPath);
            if (appIcon is not null)
            {
                e.Graphics.DrawImage(appIcon, new Rectangle(x, centerY - 8, 16, 16));
            }
            else
            {
                TextRenderer.DrawText(
                    e.Graphics, "▶", _listBox.Font, new Rectangle(x, e.Bounds.Top, 16, e.Bounds.Height),
                    textColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            x += 22;

            int rightReserve = DrawQuickNumberHint(e.Graphics, e.Bounds, row.QuickNumber, mutedColor, extraOffset: 0);

            var textRect = new Rectangle(x, e.Bounds.Top, Math.Max(10, e.Bounds.Right - x - rightReserve), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                sc.Name,
                _listBox.Font,
                textRect,
                textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            return;
        }

        // Clip item row (CurrentClip = Bold, Clip = Regular)
        ClipItem item = row.Clip!;
        bool isCurrent = row.Kind == RowKind.CurrentClip;

        // 1. Type badge (T / Image / File)
        DrawTypeBadge(e.Graphics, item.Type, x, e.Bounds.Top, e.Bounds.Height, textColor);
        x += 18;

        // 2. Source application icon (16x16)
        Bitmap? srcIcon = _clipboard.GetAppIcon(item.SourceProcessPath);
        if (srcIcon is not null)
        {
            e.Graphics.DrawImage(srcIcon, new Rectangle(x, centerY - 8, 16, 16));
        }
        else
        {
            TextRenderer.DrawText(
                e.Graphics, "•", _listBox.Font, new Rectangle(x, centerY - 8, 16, 16),
                mutedColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        x += 22;

        // 3. Right-side indicators: Pin star + Quick number (1-9)
        int pinWidth = item.IsPinned ? 18 : 0;
        if (item.IsPinned)
        {
            var pinRect = new Rectangle(e.Bounds.Right - 22, e.Bounds.Top, 18, e.Bounds.Height);
            Color pinColor = isSelected ? Color.Gold : Color.FromArgb(215, 165, 32);
            TextRenderer.DrawText(
                e.Graphics, "★", _listBox.Font, pinRect, pinColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        int rightReserveClip = DrawQuickNumberHint(e.Graphics, e.Bounds, row.QuickNumber, mutedColor, extraOffset: pinWidth);

        // 4. Display text (Bold for the current/latest clipboard item, BiDi RTL-aware for any RTL/LTR script!)
        var clipTextRect = new Rectangle(x, e.Bounds.Top, Math.Max(10, e.Bounds.Right - x - rightReserveClip), e.Bounds.Height);
        TextFormatFlags textFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        if (KeyboardLayoutHelper.IsRtlText(item.DisplayText))
        {
            textFlags |= TextFormatFlags.RightToLeft;
        }

        TextRenderer.DrawText(
            e.Graphics,
            item.DisplayText,
            isCurrent ? _boldListFont : _listBox.Font,
            clipTextRect,
            textColor,
            textFlags);
    }

    private void DrawTypeBadge(Graphics g, ClipItemType type, int x, int top, int height, Color color)
    {
        int cy = top + height / 2;
        if (type == ClipItemType.Image)
        {
            using var pen = new Pen(color, 1.2f);
            g.DrawRectangle(pen, x + 2, cy - 5, 11, 9);
            g.DrawLine(pen, x + 3, cy + 2, x + 6, cy - 1);
            g.DrawLine(pen, x + 6, cy - 1, x + 9, cy + 2);
            g.DrawLine(pen, x + 8, cy + 1, x + 11, cy - 2);
            return;
        }

        if (type == ClipItemType.Files)
        {
            using var pen = new Pen(color, 1.2f);
            g.DrawRectangle(pen, x + 2, cy - 4, 11, 8);
            g.DrawLine(pen, x + 2, cy - 4, x + 6, cy - 6);
            return;
        }

        TextRenderer.DrawText(
            g,
            type == ClipItemType.Text ? "T" : "!",
            _typeBadgeFont,
            new Rectangle(x, top, 16, height),
            color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private int DrawQuickNumberHint(Graphics g, Rectangle bounds, int number, Color color, int extraOffset)
    {
        if (number <= 0)
            return extraOffset + 8;

        var rect = new Rectangle(bounds.Right - 22 - extraOffset, bounds.Top, 16, bounds.Height);
        TextRenderer.DrawText(
            g,
            number.ToString(),
            _quickNumFont,
            rect,
            color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        return extraOffset + 24;
    }

    private void OnListMouseMove(object? sender, MouseEventArgs e)
    {
        int index = _listBox.IndexFromPoint(e.Location);
        if (index == _hoveredIndex)
            return;

        _hoveredIndex = index;

        if (index >= 0 && index < _rows.Count && _rows[index].Kind != RowKind.Divider)
        {
            if (_listBox.SelectedIndex != index)
                _listBox.SelectedIndex = index;

            RowEntry row = _rows[index];

            if (row.Kind is RowKind.CurrentClip or RowKind.Clip && row.Clip is { } clip)
            {
                _toolTip.SetToolTip(_listBox, BuildClipTooltip(clip, isCurrent: row.Kind == RowKind.CurrentClip));
            }
            else if (row.Kind == RowKind.Shortcut && row.Shortcut is { } sc)
            {
                _toolTip.SetToolTip(_listBox, $"Launch: {sc.TargetPath} {sc.Arguments}".Trim());
            }
            else if (row.Kind is RowKind.MoreRecent or RowKind.MoreStatic)
            {
                _toolTip.SetToolTip(_listBox, "Click to view more items");
            }
        }
        else
        {
            _toolTip.SetToolTip(_listBox, string.Empty);
        }
    }

    private static string BuildClipTooltip(ClipItem clip, bool isCurrent)
    {
        string body = clip.Type switch
        {
            ClipItemType.Image => $"Image: {clip.Preview}",
            ClipItemType.Files when clip.FilePaths is not null => string.Join(Environment.NewLine, clip.FilePaths.Take(10)),
            _ => clip.TextContent.Length > 500 ? clip.TextContent[..500] + "…" : clip.TextContent
        };

        var parts = new List<string>(3);
        if (isCurrent) parts.Add("Current Clipboard");
        if (!string.IsNullOrWhiteSpace(clip.SourceProcessName)) parts.Add(clip.SourceProcessName!);
        if (!string.IsNullOrWhiteSpace(clip.Alias)) parts.Add($"Alias: {clip.Alias}");

        return parts.Count == 0 ? body : $"[{string.Join("  •  ", parts)}]\n{body}";
    }

    private void OnListMouseClick(object? sender, MouseEventArgs e)
    {
        int index = _listBox.IndexFromPoint(e.Location);
        if (index < 0 || index >= _rows.Count || _rows[index].Kind == RowKind.Divider)
            return;

        _listBox.SelectedIndex = index;
        RowEntry row = _rows[index];

        if (e.Button == MouseButtons.Left)
        {
            if (row.Kind is RowKind.MoreRecent or RowKind.MoreStatic)
            {
                ShowMoreMenu(index, row.OverflowItems);
                return;
            }

            bool shiftHeld = (ModifierKeys & Keys.Shift) == Keys.Shift;
            ActivateSelected(trimmedPlain: shiftHeld, copyOnly: false);
        }
        else if (e.Button == MouseButtons.Right && row.Kind is RowKind.CurrentClip or RowKind.Clip && row.Clip is { } clip)
        {
            bool isText = clip.Type == ClipItemType.Text;
            _miPaste.Text = _storage.Settings.AutoPaste ? "Paste" : "Paste Now (Ctrl+V)";
            _miPasteTrimmed.Visible = isText;
            _miTypeText.Visible = isText;
            _miToggleStatic.Text = clip.IsPinned ? "Unpin (Move to Recent)" : "Add to Static";
            _miDelete.Text = clip.IsPinned ? "Kill Static (Delete)" : "Delete";
            _itemContextMenu.Show(_listBox, e.Location);
        }
    }

    private void ShowMoreMenu(int rowIndex, List<ClipItem>? overflowItems)
    {
        if (overflowItems is null || overflowItems.Count == 0)
            return;

        _moreContextMenu.Items.Clear();

        foreach (ClipItem item in overflowItems)
        {
            ClipItem captured = item;
            string label = captured.DisplayText.Replace("&", "&&");
            if (label.Length > 60)
                label = label[..60] + "…";

            Bitmap? icon = _clipboard.GetAppIcon(captured.SourceProcessPath);
            var mi = new ToolStripMenuItem(label, icon, (_, _) =>
            {
                bool shiftHeld = (ModifierKeys & Keys.Shift) == Keys.Shift;
                IntPtr targetHwnd = _previousForegroundWindow;
                bool autoPaste = _storage.Settings.AutoPaste;
                _storage.PromoteToCurrent(captured.Id);
                HidePopup();
                _ = _clipboard.RestoreAndPasteAsync(captured, _storage, targetHwnd, autoPaste, shiftHeld);
            });
            _moreContextMenu.Items.Add(mi);
        }

        MenuThemeHelper.ApplyTo(_moreContextMenu, _storage.Settings.Theme);
        Rectangle rect = _listBox.GetItemRectangle(rowIndex);
        Point showPoint = _listBox.PointToScreen(new Point(_listBox.Width - 2, rect.Top));
        _moreContextMenu.Show(showPoint);
    }

    private void OnSearchBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (TryHandleQuickNumber(e, allowBareDigits: string.IsNullOrEmpty(_searchBox.Text)))
            return;

        if (e.KeyCode == Keys.Down)
        {
            MoveSelection(+1);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Up)
        {
            MoveSelection(-1);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Enter)
        {
            ActivateSelected(trimmedPlain: e.Shift, copyOnly: false);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Escape)
        {
            HidePopup();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.Control && e.KeyCode == Keys.P)
        {
            ToggleStaticSelected();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.Control && e.KeyCode == Keys.T)
        {
            TypeSelected();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (TryHandleQuickNumber(e, allowBareDigits: true))
            return;

        if (e.KeyCode is Keys.Enter or Keys.Right)
        {
            RowEntry? row = GetSelectedRow();
            if (row is not null && row.Kind is RowKind.MoreRecent or RowKind.MoreStatic)
            {
                ShowMoreMenu(_listBox.SelectedIndex, row.OverflowItems);
                e.Handled = true;
                return;
            }

            if (e.KeyCode == Keys.Enter)
            {
                ActivateSelected(trimmedPlain: e.Shift, copyOnly: false);
                e.Handled = true;
            }
        }
        else if (e.KeyCode == Keys.Escape)
        {
            HidePopup();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Delete)
        {
            DeleteSelected();
            e.Handled = true;
        }
        else if (e.Control && e.KeyCode == Keys.P)
        {
            ToggleStaticSelected();
            e.Handled = true;
        }
        else if (e.Control && e.KeyCode == Keys.T)
        {
            TypeSelected();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Down)
        {
            MoveSelection(+1);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Up)
        {
            MoveSelection(-1);
            e.Handled = true;
        }
    }

    private bool TryHandleQuickNumber(KeyEventArgs e, bool allowBareDigits)
    {
        int digit = 0;
        if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9)
            digit = e.KeyCode - Keys.D0;
        else if (e.KeyCode >= Keys.NumPad1 && e.KeyCode <= Keys.NumPad9)
            digit = e.KeyCode - Keys.NumPad0;

        if (digit == 0)
            return false;

        if (!allowBareDigits && !e.Alt)
            return false;

        int targetIdx = _rows.FindIndex(r => r.QuickNumber == digit);
        if (targetIdx < 0)
            return false;

        _listBox.SelectedIndex = targetIdx;
        ActivateSelected(trimmedPlain: e.Shift, copyOnly: false);
        e.Handled = true;
        e.SuppressKeyPress = true;
        return true;
    }

    private void MoveSelection(int delta)
    {
        if (_rows.Count == 0)
            return;

        int next = _listBox.SelectedIndex;
        for (int tries = 0; tries < _rows.Count; tries++)
        {
            next += delta;
            if (next < 0) next = _rows.Count - 1;
            if (next >= _rows.Count) next = 0;

            if (_rows[next].Kind != RowKind.Divider)
            {
                _listBox.SelectedIndex = next;
                return;
            }
        }
    }

    private RowEntry? GetSelectedRow()
    {
        int idx = _listBox.SelectedIndex;
        if (idx < 0 || idx >= _rows.Count || _rows[idx].Kind == RowKind.Divider)
            return null;
        return _rows[idx];
    }

    private void ActivateSelected(bool trimmedPlain, bool copyOnly, bool forcePaste = false)
    {
        RowEntry? row = GetSelectedRow();
        if (row is null)
            return;

        if (row.Kind is RowKind.MoreRecent or RowKind.MoreStatic)
        {
            ShowMoreMenu(_listBox.SelectedIndex, row.OverflowItems);
            return;
        }

        if (row.Kind == RowKind.Shortcut && row.Shortcut is { } sc)
        {
            HidePopup();
            ClipboardService.LaunchShortcut(sc);
            return;
        }

        if (row.Kind is RowKind.CurrentClip or RowKind.Clip && row.Clip is { } clip)
        {
            IntPtr targetHwnd = _previousForegroundWindow;
            bool autoPaste = !copyOnly && (forcePaste || _storage.Settings.AutoPaste);

            _storage.PromoteToCurrent(clip.Id);
            HidePopup();
            _ = _clipboard.RestoreAndPasteAsync(clip, _storage, targetHwnd, autoPaste, trimmedPlain);
        }
    }

    private void TypeSelected()
    {
        RowEntry? row = GetSelectedRow();
        if (row is null || row.Kind is not (RowKind.CurrentClip or RowKind.Clip) || row.Clip is not { } clip)
            return;

        if (clip.Type != ClipItemType.Text || string.IsNullOrEmpty(clip.TextContent))
            return;

        IntPtr targetHwnd = _previousForegroundWindow;
        HidePopup();
        _ = _typeService.TypeTextAsync(
            clip.TextContent,
            targetHwnd,
            _storage.Settings,
            isSensitive: false,
            _notifyBalloon,
            clearClipboardOnUiThread: null);
    }

    private void ToggleStaticSelected()
    {
        RowEntry? row = GetSelectedRow();
        if (row is null || row.Kind is not (RowKind.CurrentClip or RowKind.Clip) || row.Clip is null)
            return;

        _storage.TogglePin(row.Clip.Id);
        PopulateRows(_searchBox.Text);
        ResizeAndPosition();
    }

    private void EditAliasSelected()
    {
        RowEntry? row = GetSelectedRow();
        if (row is null || row.Kind is not (RowKind.CurrentClip or RowKind.Clip) || row.Clip is null)
            return;

        _isDialogOpen = true;
        try
        {
            string? alias = PromptForText("Set Alias", "Display alias (leave empty to clear):", row.Clip.Alias ?? string.Empty);
            if (alias is not null)
            {
                _storage.SetAlias(row.Clip.Id, alias);
                PopulateRows(_searchBox.Text);
            }
        }
        finally
        {
            _isDialogOpen = false;
        }
    }

    private void DeleteSelected()
    {
        RowEntry? row = GetSelectedRow();
        if (row is null || row.Kind is not (RowKind.CurrentClip or RowKind.Clip) || row.Clip is null)
            return;

        _storage.RemoveItem(row.Clip.Id);
        PopulateRows(_searchBox.Text);
        ResizeAndPosition();
    }

    private void HidePopup()
    {
        if (_isClosing)
            return;

        _isClosing = true;
        _moreContextMenu.Close();
        Hide();
    }

    private static string? PromptForText(string title, string label, string initialValue)
    {
        using var form = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterScreen,
            ClientSize = new Size(340, 118),
            TopMost = true,
            Font = new Font("Segoe UI", 9.5f)
        };

        var lbl = new Label { Text = label, Location = new Point(12, 12), AutoSize = true };
        var txt = new TextBox { Text = initialValue, Location = new Point(12, 36), Width = 314 };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(166, 74), Size = new Size(76, 28) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(250, 74), Size = new Size(76, 28) };

        form.Controls.AddRange([lbl, txt, ok, cancel]);
        form.AcceptButton = ok;
        form.CancelButton = cancel;

        return form.ShowDialog() == DialogResult.OK ? txt.Text : null;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HidePopup();
            return;
        }

        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _boldListFont.Dispose();
            _typeBadgeFont.Dispose();
            _quickNumFont.Dispose();
            _itemContextMenu.Dispose();
            _moreContextMenu.Dispose();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
