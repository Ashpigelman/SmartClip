using SmartClip.Models;
using SmartClip.Native;
using SmartClip.Services;

namespace SmartClip.UI;

internal sealed class SettingsForm : Form
{
    private readonly StorageService _storage;
    private readonly ClipboardService _clipboard;

    // General tab controls
    private TextBox _txtHotkey = null!;
    private ComboBox _cmbTheme = null!;
    private CheckBox _chkShowSearchBar = null!;
    private ComboBox _cmbPosition = null!;
    private CheckBox _chkStartup = null!;
    private CheckBox _chkAutoPaste = null!;
    private NumericUpDown _numMaxItems = null!;
    private NumericUpDown _numMaxSizeKb = null!;

    // Type Clipboard tab controls
    private TextBox _txtTypeHotkey = null!;
    private NumericUpDown _numTypingDelay = null!;
    private ComboBox _cmbNewlineMode = null!;
    private CheckBox _chkConfirmMultiLine = null!;
    private CheckBox _chkClearSensitive = null!;

    // Static items tab
    private ListBox _lstStatic = null!;
    private List<ClipItem> _staticItems = [];

    // App shortcuts tab
    private ListBox _lstShortcuts = null!;
    private List<AppShortcut> _shortcuts = [];

    // Profiles tab
    private ListBox _lstProfiles = null!;
    private Label _lblActiveProfileHint = null!;

    private Button _btnSave = null!;
    private Label _lblConflictWarning = null!;

    private uint _recordedModifiers;
    private int _recordedKey;
    private uint _recordedTypeModifiers;
    private int _recordedTypeKey;

    public AppSettings UpdatedSettings { get; private set; }

    public SettingsForm(StorageService storage, ClipboardService clipboard, int initialTabIndex = 0, Icon? appIcon = null)
    {
        _storage = storage;
        _clipboard = clipboard;
        UpdatedSettings = storage.Settings.Clone();
        _recordedModifiers = UpdatedSettings.HotkeyModifiers;
        _recordedKey = UpdatedSettings.HotkeyKey;
        _recordedTypeModifiers = UpdatedSettings.TypeHotkeyModifiers;
        _recordedTypeKey = UpdatedSettings.TypeHotkeyKey;

        Text = "SmartClip Settings";
        if (appIcon is not null)
            Icon = appIcon;

        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(640, 465);
        MinimumSize = new Size(620, 440);
        Font = new Font("Segoe UI", 9.5f);
        Padding = new Padding(12);

        var tabs = new TabControl
        {
            Dock = DockStyle.Fill
        };

        tabs.TabPages.Add(BuildGeneralTab());
        tabs.TabPages.Add(BuildTypeClipboardTab());
        tabs.TabPages.Add(BuildStaticTab());
        tabs.TabPages.Add(BuildShortcutsTab());
        tabs.TabPages.Add(BuildProfilesTab());

        if (initialTabIndex >= 0 && initialTabIndex < tabs.TabPages.Count)
            tabs.SelectedIndex = initialTabIndex;

        var bottomBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(0, 10, 0, 0)
        };

        var btnCancel = CreateButton("Cancel", 92);
        btnCancel.DialogResult = DialogResult.Cancel;

        _btnSave = CreateButton("Save", 92);
        _btnSave.DialogResult = DialogResult.OK;
        _btnSave.Click += OnSaveClick;

        _lblConflictWarning = new Label
        {
            ForeColor = Color.FromArgb(200, 35, 35),
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
            AutoSize = true,
            Visible = false,
            Margin = new Padding(0, 7, 14, 0),
            Text = "Popup Hotkey and Type Clipboard Hotkey cannot be identical!"
        };

        bottomBar.Controls.AddRange([btnCancel, _btnSave, _lblConflictWarning]);

        Controls.Add(tabs);
        Controls.Add(bottomBar);

        AcceptButton = _btnSave;
        CancelButton = btnCancel;

        RefreshProfileScopedLists();
        RefreshProfilesList();
        ValidateHotkeys();
    }

    private static Button CreateButton(string text, int minWidth = 84) => new()
    {
        Text = text,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MinimumSize = new Size(minWidth, 30),
        Padding = new Padding(8, 2, 8, 2),
        Margin = new Padding(0, 0, 6, 6)
    };

    private TabPage BuildGeneralTab()
    {
        var page = new TabPage("General") { Padding = new Padding(14), AutoScroll = true };

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        int row = 0;

        void AddRow(string labelText, Control control)
        {
            var lbl = new Label
            {
                Text = labelText,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 8, 16, 8)
            };
            control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            control.Margin = new Padding(0, 5, 0, 5);
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(lbl, 0, row);
            table.Controls.Add(control, 1, row);
            row++;
        }

        _txtHotkey = new TextBox
        {
            ReadOnly = true,
            ShortcutsEnabled = false,
            Cursor = Cursors.Hand,
            TextAlign = HorizontalAlignment.Center,
            Text = UpdatedSettings.FormatHotkey(),
            BackColor = SystemColors.Window
        };
        _txtHotkey.Enter += (_, _) =>
        {
            _txtHotkey.BackColor = Color.FromArgb(225, 240, 255);
            _txtHotkey.Text = "Press shortcut keys... (Esc to cancel)";
        };
        _txtHotkey.Leave += (_, _) => RestoreHotkeyDisplay();
        _txtHotkey.MouseDown += (_, _) =>
        {
            _txtHotkey.Focus();
            _txtHotkey.BackColor = Color.FromArgb(225, 240, 255);
            _txtHotkey.Text = "Press shortcut keys... (Esc to cancel)";
        };
        _txtHotkey.KeyDown += OnHotkeyKeyDown;
        _txtHotkey.KeyUp += OnHotkeyKeyUp;
        AddRow("Popup Hotkey (click & press):", _txtHotkey);

        _cmbTheme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbTheme.Items.AddRange([
            "Classic — Light",
            "Classic — Dark",
            "Modern — Dark",
            "Modern — Light"
        ]);
        _cmbTheme.SelectedIndex = UpdatedSettings.Theme switch
        {
            PopupTheme.ClassicDark => 1,
            PopupTheme.ModernDark => 2,
            PopupTheme.ModernLight => 3,
            _ => 0
        };
        AddRow("Popup Theme:", _cmbTheme);

        _chkShowSearchBar = new CheckBox
        {
            Text = "Show search bar in popup (available for both Classic & Modern)",
            AutoSize = true,
            Checked = UpdatedSettings.EffectiveShowSearchBar,
            Margin = new Padding(0, 4, 0, 6)
        };
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(_chkShowSearchBar, 0, row);
        table.SetColumnSpan(_chkShowSearchBar, 2);
        row++;

        _cmbTheme.SelectedIndexChanged += (_, _) =>
        {
            // Automatically default ON for Modern themes and OFF for Classic themes (user can still toggle freely)
            bool isModern = _cmbTheme.SelectedIndex is 2 or 3;
            _chkShowSearchBar.Checked = isModern;
        };

        _cmbPosition = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbPosition.Items.AddRange(["Near Mouse Cursor", "Center of Screen", "Bottom-Right (Near Tray)"]);
        _cmbPosition.SelectedIndex = UpdatedSettings.PopupPosition switch
        {
            PopupPosition.CenterScreen => 1,
            PopupPosition.BottomRightTray => 2,
            _ => 0
        };
        AddRow("Popup Position:", _cmbPosition);

        _numMaxItems = new NumericUpDown
        {
            Minimum = 10,
            Maximum = 500,
            Value = Math.Clamp(UpdatedSettings.MaxHistoryItems, 10, 500)
        };
        AddRow("Max History Items:", _numMaxItems);

        _numMaxSizeKb = new NumericUpDown
        {
            Minimum = 32,
            Maximum = 4096,
            Increment = 64,
            Value = Math.Clamp(UpdatedSettings.MaxItemSizeBytes / 1024, 32, 4096)
        };
        AddRow("Max Text Size (KB):", _numMaxSizeKb);

        _chkAutoPaste = new CheckBox
        {
            Text = "Auto-paste (Ctrl+V) on selection",
            AutoSize = true,
            Checked = UpdatedSettings.AutoPaste,
            Margin = new Padding(0, 12, 0, 4)
        };
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(_chkAutoPaste, 0, row);
        table.SetColumnSpan(_chkAutoPaste, 2);
        row++;

        _chkStartup = new CheckBox
        {
            Text = "Start SmartClip with Windows (--minimized)",
            AutoSize = true,
            Checked = UpdatedSettings.StartWithWindows,
            Margin = new Padding(0, 4, 0, 4)
        };
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(_chkStartup, 0, row);
        table.SetColumnSpan(_chkStartup, 2);

        page.Controls.Add(table);
        return page;
    }

    private TabPage BuildTypeClipboardTab()
    {
        var page = new TabPage("Type Clipboard") { Padding = new Padding(14), AutoScroll = true };

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        int row = 0;

        void AddRow(string labelText, Control control)
        {
            var lbl = new Label
            {
                Text = labelText,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 8, 16, 8)
            };
            control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            control.Margin = new Padding(0, 5, 0, 5);
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(lbl, 0, row);
            table.Controls.Add(control, 1, row);
            row++;
        }

        _txtTypeHotkey = new TextBox
        {
            ReadOnly = true,
            ShortcutsEnabled = false,
            Cursor = Cursors.Hand,
            TextAlign = HorizontalAlignment.Center,
            Text = UpdatedSettings.FormatTypeHotkey(),
            BackColor = SystemColors.Window
        };
        _txtTypeHotkey.Enter += (_, _) =>
        {
            _txtTypeHotkey.BackColor = Color.FromArgb(225, 240, 255);
            _txtTypeHotkey.Text = "Press shortcut keys... (Esc to cancel)";
        };
        _txtTypeHotkey.Leave += (_, _) => RestoreTypeHotkeyDisplay();
        _txtTypeHotkey.MouseDown += (_, _) =>
        {
            _txtTypeHotkey.Focus();
            _txtTypeHotkey.BackColor = Color.FromArgb(225, 240, 255);
            _txtTypeHotkey.Text = "Press shortcut keys... (Esc to cancel)";
        };
        _txtTypeHotkey.KeyDown += OnTypeHotkeyKeyDown;
        _txtTypeHotkey.KeyUp += (_, _) =>
        {
            if (_txtTypeHotkey.Focused && _txtTypeHotkey.Text.EndsWith("+...", StringComparison.Ordinal))
                _txtTypeHotkey.Text = "Press shortcut keys... (Esc to cancel)";
        };
        AddRow("Type Hotkey (click & press):", _txtTypeHotkey);

        _numTypingDelay = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 100,
            Increment = 5,
            Value = Math.Clamp(UpdatedSettings.TypingDelayMs, 0, 100)
        };
        AddRow("Delay per character (ms):", _numTypingDelay);

        _cmbNewlineMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbNewlineMode.Items.AddRange([
            "Enter",
            "Shift + Enter (default — safe for chats)",
            "Ignore newlines (single line)"
        ]);
        _cmbNewlineMode.SelectedIndex = UpdatedSettings.TypingNewlineMode switch
        {
            TypingNewlineMode.ShiftEnter => 1,
            TypingNewlineMode.Ignore => 2,
            _ => 0
        };
        AddRow("Newline behavior:", _cmbNewlineMode);

        _chkConfirmMultiLine = new CheckBox
        {
            Text = "Confirm before typing multi-line text (recommended)",
            AutoSize = true,
            Checked = UpdatedSettings.ConfirmMultiLineTyping,
            Margin = new Padding(0, 12, 0, 4)
        };
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(_chkConfirmMultiLine, 0, row);
        table.SetColumnSpan(_chkConfirmMultiLine, 2);
        row++;

        _chkClearSensitive = new CheckBox
        {
            Text = "Clear clipboard automatically after typing sensitive items (passwords)",
            AutoSize = true,
            Checked = UpdatedSettings.ClearSensitiveAfterTyping,
            Margin = new Padding(0, 4, 0, 8)
        };
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(_chkClearSensitive, 0, row);
        table.SetColumnSpan(_chkClearSensitive, 2);
        row++;

        var lblSafetyNote = new Label
        {
            Text = "Safety & Notes:\n" +
                   "• Press Esc or switch windows anytime to stop typing immediately.\n" +
                   "• Texts over 500 characters require confirmation before typing.\n" +
                   "• Wrong Hebrew/English layout is detected and offered for confirmation.\n" +
                   "• Windows UIPI blocks typing into Administrator (elevated) windows from a standard process.",
            ForeColor = Color.FromArgb(95, 95, 95),
            AutoSize = true,
            MaximumSize = new Size(560, 0),
            Margin = new Padding(0, 10, 0, 4)
        };
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(lblSafetyNote, 0, row);
        table.SetColumnSpan(lblSafetyNote, 2);

        page.Controls.Add(table);
        return page;
    }

    private TabPage BuildStaticTab()
    {
        var page = new TabPage("Static Items") { Padding = new Padding(12) };

        var lbl = new Label
        {
            Text = "Permanent clips (Text / Image / Files) saved in the active profile:",
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 26,
            TextAlign = ContentAlignment.MiddleLeft
        };

        _lstStatic = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 24
        };
        _lstStatic.DrawItem += OnDrawStaticItem;

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(0, 10, 0, 0)
        };

        var btnAddText = CreateButton("Add Text...");
        btnAddText.Click += (_, _) => AddManualStatic();

        var btnEdit = CreateButton("Edit...");
        btnEdit.Click += (_, _) => EditSelectedStatic();

        var btnMoveUp = CreateButton("Move Up", 74);
        btnMoveUp.Click += (_, _) => MoveSelectedStatic(-1);

        var btnMoveDown = CreateButton("Move Down", 84);
        btnMoveDown.Click += (_, _) => MoveSelectedStatic(+1);

        var btnKill = CreateButton("Kill Static");
        btnKill.Click += (_, _) => KillSelectedStatic();

        var btnKillAll = CreateButton("Kill All Static");
        btnKillAll.Click += (_, _) =>
        {
            if (_staticItems.Count == 0) return;
            if (MessageBox.Show("Delete all Static items in the current profile?", "SmartClip",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                _storage.KillAllStatic();
                RefreshProfileScopedLists();
            }
        };

        buttons.Controls.AddRange([btnAddText, btnEdit, btnMoveUp, btnMoveDown, btnKill, btnKillAll]);

        page.Controls.Add(_lstStatic);
        page.Controls.Add(lbl);
        page.Controls.Add(buttons);
        return page;
    }

    private TabPage BuildShortcutsTab()
    {
        var page = new TabPage("App Shortcuts") { Padding = new Padding(12) };

        var lbl = new Label
        {
            Text = "Quick-launch apps shown at the bottom of the popup (e.g. Git Bash, VS Code):",
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 26,
            TextAlign = ContentAlignment.MiddleLeft
        };

        _lstShortcuts = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 24
        };
        _lstShortcuts.DrawItem += OnDrawShortcutItem;

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(0, 10, 0, 0)
        };

        var btnAdd = CreateButton("Add...");
        btnAdd.Click += (_, _) => AddOrEditShortcut(existingIndex: -1);

        var btnEdit = CreateButton("Edit...");
        btnEdit.Click += (_, _) =>
        {
            if (_lstShortcuts.SelectedIndex >= 0)
                AddOrEditShortcut(_lstShortcuts.SelectedIndex);
        };

        var btnRemove = CreateButton("Remove");
        btnRemove.Click += (_, _) =>
        {
            int idx = _lstShortcuts.SelectedIndex;
            if (idx < 0 || idx >= _shortcuts.Count) return;
            _shortcuts.RemoveAt(idx);
            _storage.SaveShortcuts(_shortcuts);
            RefreshProfileScopedLists();
        };

        var btnUp = CreateButton("Move Up", 74);
        btnUp.Click += (_, _) => MoveShortcut(-1);

        var btnDown = CreateButton("Move Down", 84);
        btnDown.Click += (_, _) => MoveShortcut(+1);

        buttons.Controls.AddRange([btnAdd, btnEdit, btnRemove, btnUp, btnDown]);

        page.Controls.Add(_lstShortcuts);
        page.Controls.Add(lbl);
        page.Controls.Add(buttons);
        return page;
    }

    private void OnDrawStaticItem(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0 || e.Index >= _staticItems.Count)
            return;

        ClipItem item = _staticItems[e.Index];
        int x = e.Bounds.Left + 6;
        int cy = e.Bounds.Top + e.Bounds.Height / 2;

        Bitmap? icon = _clipboard.GetAppIcon(item.SourceProcessPath);
        if (icon is not null)
        {
            e.Graphics.DrawImage(icon, new Rectangle(x, cy - 8, 16, 16));
        }
        else
        {
            TextRenderer.DrawText(
                e.Graphics, "★", _lstStatic.Font, new Rectangle(x, e.Bounds.Top, 16, e.Bounds.Height),
                Color.Goldenrod, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        x += 22;

        string tag = item.Type switch
        {
            ClipItemType.Image => "[IMG]",
            ClipItemType.Files => "[FILE]",
            _ => "[TXT]"
        };
        string text = !string.IsNullOrWhiteSpace(item.Alias)
            ? $"{tag} {item.Alias} — {item.Preview}"
            : $"{tag} {item.Preview}";

        var rect = new Rectangle(x, e.Bounds.Top, Math.Max(10, e.Bounds.Right - x - 4), e.Bounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            text,
            _lstStatic.Font,
            rect,
            e.ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        e.DrawFocusRectangle();
    }

    private void OnDrawShortcutItem(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0 || e.Index >= _shortcuts.Count)
            return;

        AppShortcut sc = _shortcuts[e.Index];
        int x = e.Bounds.Left + 6;
        int cy = e.Bounds.Top + e.Bounds.Height / 2;

        Bitmap? icon = _clipboard.GetAppIcon(sc.TargetPath);
        if (icon is not null)
        {
            e.Graphics.DrawImage(icon, new Rectangle(x, cy - 8, 16, 16));
        }
        x += 22;

        string text = $"{sc.Name}   ({sc.TargetPath})";
        var rect = new Rectangle(x, e.Bounds.Top, Math.Max(10, e.Bounds.Right - x - 4), e.Bounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            text,
            _lstShortcuts.Font,
            rect,
            e.ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        e.DrawFocusRectangle();
    }

    private TabPage BuildProfilesTab()
    {
        var page = new TabPage("Profiles") { Padding = new Padding(12) };

        _lblActiveProfileHint = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Padding = new Padding(0, 0, 0, 8)
        };

        _lstProfiles = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false
        };

        var buttonsPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            Padding = new Padding(0, 10, 0, 0)
        };

        var row1 = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true
        };

        var btnActivate = CreateButton("Set Active");
        btnActivate.Click += (_, _) => ActivateSelectedProfile();

        var btnNew = CreateButton("New...");
        btnNew.Click += (_, _) => CreateProfile(duplicate: false);

        var btnDup = CreateButton("Duplicate...");
        btnDup.Click += (_, _) => CreateProfile(duplicate: true);

        var btnRename = CreateButton("Rename...");
        btnRename.Click += (_, _) => RenameSelectedProfile();

        var btnDelete = CreateButton("Delete");
        btnDelete.Click += (_, _) => DeleteSelectedProfile();

        row1.Controls.AddRange([btnActivate, btnNew, btnDup, btnRename, btnDelete]);

        var row2 = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(0, 4, 0, 0)
        };

        var btnExport = CreateButton("Export Profile...", 130);
        btnExport.Click += (_, _) => ExportSelectedProfile();

        var btnImport = CreateButton("Import Profile...", 130);
        btnImport.Click += (_, _) => ImportProfileFromFile();

        row2.Controls.AddRange([btnExport, btnImport]);

        buttonsPanel.Controls.Add(row2);
        buttonsPanel.Controls.Add(row1);

        page.Controls.Add(_lstProfiles);
        page.Controls.Add(_lblActiveProfileHint);
        page.Controls.Add(buttonsPanel);
        return page;
    }

    private void RefreshProfileScopedLists()
    {
        _staticItems = _storage.GetPinnedItems().ToList();
        _lstStatic.Items.Clear();
        foreach (ClipItem item in _staticItems)
        {
            string tag = item.Type switch
            {
                ClipItemType.Image => "[IMG]",
                ClipItemType.Files => "[FILE]",
                _ => "[TXT]"
            };
            string label = !string.IsNullOrWhiteSpace(item.Alias)
                ? $"{tag} {item.Alias} — {item.Preview}"
                : $"{tag} {item.Preview}";
            _lstStatic.Items.Add(label);
        }

        _shortcuts = _storage.GetShortcuts().ToList();
        _lstShortcuts.Items.Clear();
        foreach (AppShortcut sc in _shortcuts)
        {
            _lstShortcuts.Items.Add(sc.Name);
        }
    }

    private void RefreshProfilesList()
    {
        _lblActiveProfileHint.Text = $"Active Profile: {_storage.ActiveProfile.Name}";
        _lstProfiles.Items.Clear();

        foreach (ProfileInfo p in _storage.Settings.Profiles)
        {
            string suffix = p.Id == _storage.Settings.ActiveProfileId ? "  (Active)" : string.Empty;
            _lstProfiles.Items.Add(p.Name + suffix);
        }

        int activeIdx = _storage.Settings.Profiles.FindIndex(p => p.Id == _storage.Settings.ActiveProfileId);
        if (activeIdx >= 0)
            _lstProfiles.SelectedIndex = activeIdx;
    }

    private void AddManualStatic()
    {
        using var dlg = new Form
        {
            Text = "Add Static Text",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(420, 235),
            Font = new Font("Segoe UI", 9.5f)
        };

        var lblAlias = new Label { Text = "Alias (optional short name):", Location = new Point(12, 12), AutoSize = true };
        var txtAlias = new TextBox { Location = new Point(12, 34), Width = 394 };
        var lblText = new Label { Text = "Text content:", Location = new Point(12, 68), AutoSize = true };
        var txtContent = new TextBox
        {
            Location = new Point(12, 90),
            Size = new Size(394, 92),
            Multiline = true,
            ScrollBars = ScrollBars.Vertical
        };
        var ok = new Button { Text = "Add", DialogResult = DialogResult.OK, Location = new Point(236, 194), Size = new Size(80, 30) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(324, 194), Size = new Size(82, 30) };

        dlg.Controls.AddRange([lblAlias, txtAlias, lblText, txtContent, ok, cancel]);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;

        if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(txtContent.Text))
        {
            _storage.AddManualStaticText(txtContent.Text, txtAlias.Text);
            RefreshProfileScopedLists();
        }
    }

    private void EditSelectedStatic()
    {
        int idx = _lstStatic.SelectedIndex;
        if (idx < 0 || idx >= _staticItems.Count) return;

        ClipItem item = _staticItems[idx];

        if (item.Type != ClipItemType.Text)
        {
            string? alias = PromptSingleLine("Edit Static Alias", "Alias (leave empty to clear):", item.Alias ?? string.Empty);
            if (alias is not null)
            {
                _storage.UpdateStaticItem(item.Id, null, alias);
                RefreshProfileScopedLists();
                _lstStatic.SelectedIndex = Math.Min(idx, _lstStatic.Items.Count - 1);
            }
            return;
        }

        using var dlg = new Form
        {
            Text = "Edit Static Item",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(420, 235),
            Font = new Font("Segoe UI", 9.5f)
        };

        var lblAlias = new Label { Text = "Alias (optional short name):", Location = new Point(12, 12), AutoSize = true };
        var txtAlias = new TextBox { Location = new Point(12, 34), Width = 394, Text = item.Alias ?? string.Empty };
        var lblText = new Label { Text = "Text content:", Location = new Point(12, 68), AutoSize = true };
        var txtContent = new TextBox
        {
            Location = new Point(12, 90),
            Size = new Size(394, 92),
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Text = item.TextContent
        };
        var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, Location = new Point(236, 194), Size = new Size(80, 30) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(324, 194), Size = new Size(82, 30) };

        dlg.Controls.AddRange([lblAlias, txtAlias, lblText, txtContent, ok, cancel]);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;

        if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(txtContent.Text))
        {
            _storage.UpdateStaticItem(item.Id, txtContent.Text, txtAlias.Text);
            RefreshProfileScopedLists();
            _lstStatic.SelectedIndex = Math.Min(idx, _lstStatic.Items.Count - 1);
        }
    }

    private void MoveSelectedStatic(int delta)
    {
        int idx = _lstStatic.SelectedIndex;
        if (idx < 0 || idx >= _staticItems.Count) return;

        string id = _staticItems[idx].Id;
        if (_storage.MoveStaticItem(id, delta))
        {
            RefreshProfileScopedLists();
            int newIdx = _staticItems.FindIndex(i => i.Id == id);
            if (newIdx >= 0)
                _lstStatic.SelectedIndex = newIdx;
        }
    }

    private void KillSelectedStatic()
    {
        int idx = _lstStatic.SelectedIndex;
        if (idx < 0 || idx >= _staticItems.Count) return;

        _storage.RemoveItem(_staticItems[idx].Id);
        RefreshProfileScopedLists();
    }

    private void AddOrEditShortcut(int existingIndex)
    {
        AppShortcut? existing = existingIndex >= 0 && existingIndex < _shortcuts.Count
            ? _shortcuts[existingIndex]
            : null;

        using var dlg = new Form
        {
            Text = existing is null ? "Add App Shortcut" : "Edit App Shortcut",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(450, 215),
            Font = new Font("Segoe UI", 9.5f)
        };

        var lblName = new Label { Text = "Display Name (e.g. Git Bash, VS Code):", Location = new Point(12, 12), AutoSize = true };
        var txtName = new TextBox { Location = new Point(12, 34), Width = 424, Text = existing?.Name ?? string.Empty };

        var lblPath = new Label { Text = "Application / File Path:", Location = new Point(12, 68), AutoSize = true };
        var txtPath = new TextBox { Location = new Point(12, 90), Width = 330, Text = existing?.TargetPath ?? string.Empty };
        var btnBrowse = new Button { Text = "Browse...", Location = new Point(350, 89), Size = new Size(86, 26) };
        btnBrowse.Click += (_, _) =>
        {
            using var ofd = new OpenFileDialog
            {
                Title = "Select Application or Shortcut",
                Filter = "Applications & Shortcuts (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|All files (*.*)|*.*",
                DereferenceLinks = false
            };
            if (ofd.ShowDialog(dlg) == DialogResult.OK)
            {
                txtPath.Text = ofd.FileName;
                if (string.IsNullOrWhiteSpace(txtName.Text))
                    txtName.Text = Path.GetFileNameWithoutExtension(ofd.FileName);
            }
        };

        var lblArgs = new Label { Text = "Arguments (optional):", Location = new Point(12, 124), AutoSize = true };
        var txtArgs = new TextBox { Location = new Point(12, 146), Width = 240, Text = existing?.Arguments ?? string.Empty };

        var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, Location = new Point(268, 172), Size = new Size(80, 30) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(356, 172), Size = new Size(80, 30) };

        dlg.Controls.AddRange([lblName, txtName, lblPath, txtPath, btnBrowse, lblArgs, txtArgs, ok, cancel]);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;

        if (dlg.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(txtPath.Text))
            return;

        string name = string.IsNullOrWhiteSpace(txtName.Text)
            ? Path.GetFileNameWithoutExtension(txtPath.Text)
            : txtName.Text.Trim();

        if (existing is null)
        {
            _shortcuts.Add(new AppShortcut
            {
                Name = name,
                TargetPath = txtPath.Text.Trim(),
                Arguments = txtArgs.Text.Trim()
            });
        }
        else
        {
            existing.Name = name;
            existing.TargetPath = txtPath.Text.Trim();
            existing.Arguments = txtArgs.Text.Trim();
        }

        _storage.SaveShortcuts(_shortcuts);
        RefreshProfileScopedLists();
    }

    private void MoveShortcut(int delta)
    {
        int idx = _lstShortcuts.SelectedIndex;
        int target = idx + delta;
        if (idx < 0 || target < 0 || target >= _shortcuts.Count)
            return;

        (_shortcuts[idx], _shortcuts[target]) = (_shortcuts[target], _shortcuts[idx]);
        _storage.SaveShortcuts(_shortcuts);
        RefreshProfileScopedLists();
        _lstShortcuts.SelectedIndex = target;
    }

    private void ActivateSelectedProfile()
    {
        int idx = _lstProfiles.SelectedIndex;
        if (idx < 0 || idx >= _storage.Settings.Profiles.Count) return;

        ProfileInfo selected = _storage.Settings.Profiles[idx];
        _storage.SwitchProfile(selected.Id);
        UpdatedSettings.ActiveProfileId = selected.Id;
        UpdatedSettings.Profiles = _storage.Settings.Profiles.Select(p => new ProfileInfo { Id = p.Id, Name = p.Name }).ToList();

        RefreshProfilesList();
        RefreshProfileScopedLists();
    }

    private void CreateProfile(bool duplicate)
    {
        string? name = PromptSingleLine(
            duplicate ? "Duplicate Profile" : "New Profile",
            "Profile name (e.g. Work, Personal, Dev):",
            string.Empty);

        if (string.IsNullOrWhiteSpace(name))
            return;

        ProfileInfo created = _storage.CreateProfile(name, duplicateCurrent: duplicate);
        _storage.SwitchProfile(created.Id);
        UpdatedSettings.ActiveProfileId = created.Id;
        UpdatedSettings.Profiles = _storage.Settings.Profiles.Select(p => new ProfileInfo { Id = p.Id, Name = p.Name }).ToList();

        RefreshProfilesList();
        RefreshProfileScopedLists();
    }

    private void RenameSelectedProfile()
    {
        int idx = _lstProfiles.SelectedIndex;
        if (idx < 0 || idx >= _storage.Settings.Profiles.Count) return;

        ProfileInfo selected = _storage.Settings.Profiles[idx];
        string? newName = PromptSingleLine("Rename Profile", "New profile name:", selected.Name);
        if (string.IsNullOrWhiteSpace(newName))
            return;

        _storage.RenameProfile(selected.Id, newName);
        UpdatedSettings.Profiles = _storage.Settings.Profiles.Select(p => new ProfileInfo { Id = p.Id, Name = p.Name }).ToList();
        RefreshProfilesList();
    }

    private void DeleteSelectedProfile()
    {
        int idx = _lstProfiles.SelectedIndex;
        if (idx < 0 || idx >= _storage.Settings.Profiles.Count) return;

        if (_storage.Settings.Profiles.Count <= 1)
        {
            MessageBox.Show("Cannot delete the last remaining profile.", "SmartClip",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ProfileInfo selected = _storage.Settings.Profiles[idx];
        if (MessageBox.Show($"Delete profile '{selected.Name}' and all its saved clips?", "SmartClip",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        _storage.DeleteProfile(selected.Id);
        UpdatedSettings.ActiveProfileId = _storage.Settings.ActiveProfileId;
        UpdatedSettings.Profiles = _storage.Settings.Profiles.Select(p => new ProfileInfo { Id = p.Id, Name = p.Name }).ToList();

        RefreshProfilesList();
        RefreshProfileScopedLists();
    }

    private void ExportSelectedProfile()
    {
        int idx = _lstProfiles.SelectedIndex;
        if (idx < 0 || idx >= _storage.Settings.Profiles.Count) return;

        ProfileInfo selected = _storage.Settings.Profiles[idx];
        using var sfd = new SaveFileDialog
        {
            Title = $"Export Profile '{selected.Name}'",
            Filter = "SmartClip Profile (*.smartclip;*.zip)|*.smartclip;*.zip",
            FileName = $"{selected.Name}.smartclip"
        };

        if (sfd.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            _storage.ExportProfile(selected.Id, sfd.FileName);
            MessageBox.Show($"Profile '{selected.Name}' exported successfully!", "SmartClip",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to export profile:\n{ex.Message}", "SmartClip",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ImportProfileFromFile()
    {
        using var ofd = new OpenFileDialog
        {
            Title = "Import SmartClip Profile",
            Filter = "SmartClip Profile (*.smartclip;*.zip)|*.smartclip;*.zip|All files (*.*)|*.*"
        };

        if (ofd.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            ProfileInfo imported = _storage.ImportProfile(ofd.FileName);
            UpdatedSettings.ActiveProfileId = imported.Id;
            UpdatedSettings.Profiles = _storage.Settings.Profiles
                .Select(p => new ProfileInfo { Id = p.Id, Name = p.Name })
                .ToList();

            RefreshProfilesList();
            RefreshProfileScopedLists();

            MessageBox.Show($"Profile '{imported.Name}' imported and activated!", "SmartClip",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to import profile:\n{ex.Message}", "SmartClip",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private string? PromptSingleLine(string title, string label, string initialValue)
    {
        using var form = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(360, 125),
            Font = new Font("Segoe UI", 9.5f)
        };

        var lbl = new Label { Text = label, Location = new Point(12, 12), AutoSize = true };
        var txt = new TextBox { Text = initialValue, Location = new Point(12, 36), Width = 334 };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(182, 78), Size = new Size(78, 30) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(268, 78), Size = new Size(78, 30) };

        form.Controls.AddRange([lbl, txt, ok, cancel]);
        form.AcceptButton = ok;
        form.CancelButton = cancel;

        return form.ShowDialog(this) == DialogResult.OK ? txt.Text : null;
    }

    private void RestoreHotkeyDisplay()
    {
        _txtHotkey.BackColor = HasHotkeyConflict() ? Color.FromArgb(255, 230, 230) : SystemColors.Window;
        var preview = new AppSettings
        {
            HotkeyModifiers = _recordedModifiers,
            HotkeyKey = _recordedKey
        };
        _txtHotkey.Text = preview.FormatHotkey();
    }

    private void OnHotkeyKeyDown(object? sender, KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;

        if (e.KeyCode == Keys.Escape)
        {
            RestoreHotkeyDisplay();
            _cmbTheme.Focus();
            return;
        }

        uint mods = 0;
        if (e.Control) mods |= NativeMethods.MOD_CONTROL;
        if (e.Alt) mods |= NativeMethods.MOD_ALT;
        if (e.Shift) mods |= NativeMethods.MOD_SHIFT;

        // Show held modifiers live while user is pressing the combination
        if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
        {
            var held = new List<string>(4);
            if (e.Control) held.Add("Ctrl");
            if (e.Alt) held.Add("Alt");
            if (e.Shift) held.Add("Shift");
            if (held.Count > 0)
                _txtHotkey.Text = string.Join("+", held) + "+...";
            return;
        }

        // Allow F1-F12 without modifiers, otherwise require at least one modifier (Ctrl/Alt/Shift)
        bool isFunctionKey = e.KeyCode >= Keys.F1 && e.KeyCode <= Keys.F12;
        if (mods == 0 && !isFunctionKey)
        {
            _txtHotkey.Text = "Hold Ctrl / Alt / Shift + Key (or F1-F12)";
            return;
        }

        _recordedModifiers = mods;
        _recordedKey = (int)e.KeyCode;
        RestoreHotkeyDisplay();
        ValidateHotkeys();
        _cmbTheme.Focus();
    }

    private void OnHotkeyKeyUp(object? sender, KeyEventArgs e)
    {
        if (_txtHotkey.Focused && _txtHotkey.Text.EndsWith("+...", StringComparison.Ordinal))
        {
            _txtHotkey.Text = "Press shortcut keys... (Esc to cancel)";
        }
    }

    private void RestoreTypeHotkeyDisplay()
    {
        _txtTypeHotkey.BackColor = HasHotkeyConflict() ? Color.FromArgb(255, 230, 230) : SystemColors.Window;
        _txtTypeHotkey.Text = AppSettings.FormatKeyCombo(_recordedTypeModifiers, _recordedTypeKey);
    }

    private void OnTypeHotkeyKeyDown(object? sender, KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;

        if (e.KeyCode == Keys.Escape)
        {
            RestoreTypeHotkeyDisplay();
            _numTypingDelay.Focus();
            return;
        }

        uint mods = 0;
        if (e.Control) mods |= NativeMethods.MOD_CONTROL;
        if (e.Alt) mods |= NativeMethods.MOD_ALT;
        if (e.Shift) mods |= NativeMethods.MOD_SHIFT;

        if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
        {
            var held = new List<string>(4);
            if (e.Control) held.Add("Ctrl");
            if (e.Alt) held.Add("Alt");
            if (e.Shift) held.Add("Shift");
            if (held.Count > 0)
                _txtTypeHotkey.Text = string.Join("+", held) + "+...";
            return;
        }

        bool isFunctionKey = e.KeyCode >= Keys.F1 && e.KeyCode <= Keys.F12;
        if (mods == 0 && !isFunctionKey)
        {
            _txtTypeHotkey.Text = "Hold Ctrl / Alt / Shift + Key (or F1-F12)";
            return;
        }

        _recordedTypeModifiers = mods;
        _recordedTypeKey = (int)e.KeyCode;
        RestoreTypeHotkeyDisplay();
        ValidateHotkeys();
        _numTypingDelay.Focus();
    }

    private bool HasHotkeyConflict() =>
        _recordedModifiers == _recordedTypeModifiers && _recordedKey == _recordedTypeKey;

    private void ValidateHotkeys()
    {
        bool conflict = HasHotkeyConflict();
        _lblConflictWarning.Visible = conflict;
        _btnSave.Enabled = !conflict;

        Color conflictBg = Color.FromArgb(255, 230, 230);
        if (!_txtHotkey.Focused)
            _txtHotkey.BackColor = conflict ? conflictBg : SystemColors.Window;
        if (!_txtTypeHotkey.Focused)
            _txtTypeHotkey.BackColor = conflict ? conflictBg : SystemColors.Window;
    }

    private void OnSaveClick(object? sender, EventArgs e)
    {
        if (HasHotkeyConflict())
        {
            ValidateHotkeys();
            DialogResult = DialogResult.None;
            MessageBox.Show(
                "Popup Hotkey and Type Clipboard Hotkey cannot be the same.\nPlease choose a different shortcut before saving.",
                "SmartClip",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }
        UpdatedSettings.HotkeyModifiers = _recordedModifiers;
        UpdatedSettings.HotkeyKey = _recordedKey;
        UpdatedSettings.Theme = _cmbTheme.SelectedIndex switch
        {
            1 => PopupTheme.ClassicDark,
            2 => PopupTheme.ModernDark,
            3 => PopupTheme.ModernLight,
            _ => PopupTheme.ClassicLight
        };
        UpdatedSettings.ShowSearchBar = _chkShowSearchBar.Checked;
        UpdatedSettings.PopupPosition = _cmbPosition.SelectedIndex switch
        {
            1 => PopupPosition.CenterScreen,
            2 => PopupPosition.BottomRightTray,
            _ => PopupPosition.NearCursor
        };
        UpdatedSettings.MaxHistoryItems = (int)_numMaxItems.Value;
        UpdatedSettings.MaxItemSizeBytes = (int)_numMaxSizeKb.Value * 1024;
        UpdatedSettings.AutoPaste = _chkAutoPaste.Checked;
        UpdatedSettings.StartWithWindows = _chkStartup.Checked;

        UpdatedSettings.TypeHotkeyModifiers = _recordedTypeModifiers;
        UpdatedSettings.TypeHotkeyKey = _recordedTypeKey;
        UpdatedSettings.TypingDelayMs = (int)_numTypingDelay.Value;
        UpdatedSettings.TypingNewlineMode = _cmbNewlineMode.SelectedIndex switch
        {
            1 => TypingNewlineMode.ShiftEnter,
            2 => TypingNewlineMode.Ignore,
            _ => TypingNewlineMode.Enter
        };
        UpdatedSettings.ConfirmMultiLineTyping = _chkConfirmMultiLine.Checked;
        UpdatedSettings.ClearSensitiveAfterTyping = _chkClearSensitive.Checked;

        UpdatedSettings.ActiveProfileId = _storage.Settings.ActiveProfileId;
        UpdatedSettings.Profiles = _storage.Settings.Profiles
            .Select(p => new ProfileInfo { Id = p.Id, Name = p.Name })
            .ToList();
    }
}
