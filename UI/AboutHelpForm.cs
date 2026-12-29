using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;
using SmartClip.Models;
using SmartClip.Native;

namespace SmartClip.UI;

internal sealed class AboutForm : Form
{
    private readonly Bitmap _logoBitmap;
    private readonly bool _isDark;

    public AboutForm(Icon appIcon, PopupTheme theme)
    {
        _isDark = theme is PopupTheme.ModernDark or PopupTheme.ClassicDark;

        Text = "About SmartClip";
        Icon = appIcon;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        Color windowBg = _isDark ? Color.FromArgb(28, 28, 28) : Color.FromArgb(245, 247, 250);
        Color cardBg = _isDark ? Color.FromArgb(36, 36, 36) : Color.White;
        Color borderColor = _isDark ? Color.FromArgb(62, 62, 62) : Color.FromArgb(215, 220, 228);
        Color titleColor = _isDark ? Color.FromArgb(245, 245, 245) : Color.FromArgb(22, 34, 54);
        Color subColor = _isDark ? Color.FromArgb(175, 175, 175) : Color.FromArgb(95, 106, 120);
        Color accentColor = _isDark ? Color.FromArgb(96, 190, 255) : Color.FromArgb(0, 103, 192);
        Color bodyColor = _isDark ? Color.FromArgb(220, 220, 220) : Color.FromArgb(52, 58, 66);

        BackColor = windowBg;
        _logoBitmap = RenderHighResLogo(appIcon, 72);

        var root = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(24, 22, 24, 20),
            MinimumSize = new Size(460, 0),
            BackColor = windowBg
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // 1. Logo + App Name + Version + Copyright (AutoSize, zero clipping)
        var header = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            ColumnCount = 2,
            Margin = new Padding(0, 0, 0, 16),
            BackColor = Color.Transparent
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var picLogo = new PictureBox
        {
            Image = _logoBitmap,
            Size = new Size(72, 72),
            SizeMode = PictureBoxSizeMode.Zoom,
            Margin = new Padding(0, 2, 18, 0),
            BackColor = Color.Transparent
        };

        var titleStack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent
        };

        titleStack.Controls.Add(new Label
        {
            Text = "SmartClip",
            Font = new Font("Segoe UI", 17f, FontStyle.Bold),
            ForeColor = titleColor,
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 4)
        });

        Version? v = Assembly.GetExecutingAssembly().GetName().Version;
        string versionText = v is not null ? $"Version {v.Major}.{v.Minor}.{v.Build}" : "Version 1.1.0";

        titleStack.Controls.Add(new Label
        {
            Text = versionText,
            Font = new Font("Segoe UI", 10f),
            ForeColor = subColor,
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 4)
        });

        titleStack.Controls.Add(new Label
        {
            Text = "© Alexey Shpigelman",
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = accentColor,
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding(0)
        });

        header.Controls.Add(picLogo, 0, 0);
        header.Controls.Add(titleStack, 1, 0);
        root.Controls.Add(header);

        // 2. Description Card
        var cardBorder = new Panel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            Padding = new Padding(1),
            BackColor = borderColor,
            Margin = new Padding(0, 0, 0, 16)
        };

        var cardInner = new Panel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 12, 14, 12),
            BackColor = cardBg
        };

        var lblDesc = new Label
        {
            Text = "SmartClip is a fast, lightweight, privacy-first clipboard manager.\n\n" +
                   "Keep your recent text, screenshots, and files within instant reach. Save reusable snippets, " +
                   "add quick-launch app shortcuts, and separate work from personal use with isolated profiles " +
                   "stored locally on your machine.",
            Font = new Font("Segoe UI", 9.3f),
            ForeColor = bodyColor,
            MaximumSize = new Size(420, 0),
            AutoSize = true,
            UseMnemonic = false
        };

        cardInner.Controls.Add(lblDesc);
        cardBorder.Controls.Add(cardInner);
        root.Controls.Add(cardBorder);

        // 3. Contact + Close button row
        var bottomRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            Margin = new Padding(0),
            BackColor = Color.Transparent
        };
        bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var contactPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 0, 0),
            BackColor = Color.Transparent
        };

        contactPanel.Controls.Add(new Label
        {
            Text = "Contact:",
            ForeColor = subColor,
            AutoSize = true,
            Margin = new Padding(0, 0, 4, 0)
        });

        var lnkEmail = new LinkLabel
        {
            Text = "ashpigelman@gmail.com",
            AutoSize = true,
            LinkColor = accentColor,
            ActiveLinkColor = accentColor,
            VisitedLinkColor = accentColor,
            Margin = new Padding(0)
        };
        lnkEmail.LinkClicked += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("mailto:ashpigelman@gmail.com") { UseShellExecute = true });
            }
            catch
            {
                Clipboard.SetText("ashpigelman@gmail.com");
            }
        };
        contactPanel.Controls.Add(lnkEmail);

        var btnClose = new Button
        {
            Text = "Close",
            DialogResult = DialogResult.OK,
            MinimumSize = new Size(92, 32),
            AutoSize = true,
            FlatStyle = _isDark ? FlatStyle.Flat : FlatStyle.Standard,
            BackColor = _isDark ? Color.FromArgb(52, 52, 52) : SystemColors.Control,
            ForeColor = _isDark ? Color.White : SystemColors.ControlText,
            Margin = new Padding(12, 0, 0, 0)
        };
        if (_isDark)
            btnClose.FlatAppearance.BorderColor = Color.FromArgb(85, 85, 85);

        bottomRow.Controls.Add(contactPanel, 0, 0);
        bottomRow.Controls.Add(btnClose, 1, 0);
        root.Controls.Add(bottomRow);

        Controls.Add(root);
        AcceptButton = btnClose;
        CancelButton = btnClose;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_isDark)
            NativeMethods.ApplyDarkTitleBar(Handle, dark: true);
    }

    private static Bitmap RenderHighResLogo(Icon icon, int size)
    {
        using var sizedIcon = new Icon(icon, new Size(size, size));
        var bmp = new Bitmap(size, size);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Color.Transparent);
        g.DrawIcon(sizedIcon, new Rectangle(0, 0, size, size));
        return bmp;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _logoBitmap.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class HelpForm : Form
{
    private readonly bool _isDark;

    public HelpForm(Icon appIcon, string currentHotkey, string currentTypeHotkey, PopupTheme theme)
    {
        _isDark = theme is PopupTheme.ModernDark or PopupTheme.ClassicDark;

        Text = "SmartClip Help";
        Icon = appIcon;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(560, 440);
        MinimumSize = new Size(480, 360);
        Font = new Font("Segoe UI", 9.5f);

        Color windowBg = _isDark ? Color.FromArgb(28, 28, 28) : Color.FromArgb(242, 244, 248);
        Color cardBg = _isDark ? Color.FromArgb(36, 36, 36) : Color.White;
        Color borderColor = _isDark ? Color.FromArgb(62, 62, 62) : Color.FromArgb(212, 218, 226);
        Color titleColor = _isDark ? Color.FromArgb(245, 245, 245) : Color.FromArgb(22, 34, 54);
        Color accentColor = _isDark ? Color.FromArgb(96, 190, 255) : Color.FromArgb(0, 103, 192);
        Color bodyColor = _isDark ? Color.FromArgb(222, 222, 222) : Color.FromArgb(48, 54, 62);
        Color footerBg = _isDark ? Color.FromArgb(24, 24, 24) : Color.FromArgb(236, 239, 244);

        BackColor = windowBg;

        var contentPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18, 16, 18, 16),
            BackColor = windowBg
        };

        var lblHeader = new Label
        {
            Text = "Quick Help & Shortcuts",
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            ForeColor = titleColor,
            Dock = DockStyle.Top,
            Height = 32,
            UseMnemonic = false
        };

        var cardBorder = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(1),
            BackColor = borderColor
        };

        var cardInner = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 12, 10, 12),
            BackColor = cardBg
        };

        var helpBox = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = cardBg,
            ForeColor = bodyColor,
            ReadOnly = true,
            TabStop = false,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            Font = new Font("Segoe UI", 9.4f)
        };

        AppendHelpLine(helpBox, $"Open Popup ({currentHotkey}): ", "Press your global hotkey anytime or Left-Click the System Tray icon.", accentColor, bodyColor);
        AppendHelpLine(helpBox, $"Type Clipboard ({currentTypeHotkey}): ", "Simulates real keystrokes (for no-paste fields, RDP/VMs, consoles). Also available via Ctrl+T or Right-Click → Type on any text item. Press Esc or switch windows anytime to stop immediately.", accentColor, bodyColor);
        AppendHelpLine(helpBox, "Fast Paste: ", "Click any clip, press Enter, or press quick keys 1–9 to paste immediately. The selected item moves to the top as your Current Clipboard.", accentColor, bodyColor);
        AppendHelpLine(helpBox, "Plain / Trimmed Paste: ", "Hold Shift + Click (or Right-Click → Paste Trimmed) to paste clean trimmed text, or choose Copy Only.", accentColor, bodyColor);
        AppendHelpLine(helpBox, "Static Items (Permanent): ", "Right-Click a clip → Add to Static (or Ctrl+P). Edit text, set a short Alias, or reorder them in Settings → Static Items.", accentColor, bodyColor);
        AppendHelpLine(helpBox, "App Shortcuts: ", "Add your favorite apps (Git Bash, VS Code, Terminal, etc.) in Settings → App Shortcuts to launch them from the bottom of the popup.", accentColor, bodyColor);
        AppendHelpLine(helpBox, "Profiles & Backup: ", "Switch profiles from the tray menu, or Create / Duplicate / Export / Import (.smartclip) profiles in Settings → Profiles.", accentColor, bodyColor);
        AppendHelpLine(helpBox, "Themes & Position: ", "Switch between Classic (Light/Dark) and Modern (Dark/Light), and choose popup placement from the tray menu or Settings.", accentColor, bodyColor);
        AppendHelpLine(helpBox, "Privacy & Pause: ", "Password managers are ignored automatically. Use 'Pause Clipboard Recording' in the tray menu to pause capture temporarily (shown by an orange dot on the icon).", accentColor, bodyColor);

        cardInner.Controls.Add(helpBox);
        cardBorder.Controls.Add(cardInner);

        contentPanel.Controls.Add(cardBorder);
        contentPanel.Controls.Add(lblHeader);

        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 54,
            BackColor = footerBg,
            Padding = new Padding(16, 10, 18, 10)
        };

        var dividerBottom = new Panel
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = borderColor
        };

        var btnClose = new Button
        {
            Text = "Close",
            DialogResult = DialogResult.OK,
            Dock = DockStyle.Right,
            Width = 96,
            FlatStyle = _isDark ? FlatStyle.Flat : FlatStyle.Standard,
            BackColor = _isDark ? Color.FromArgb(52, 52, 52) : SystemColors.Control,
            ForeColor = _isDark ? Color.White : SystemColors.ControlText
        };
        if (_isDark)
            btnClose.FlatAppearance.BorderColor = Color.FromArgb(85, 85, 85);

        footer.Controls.Add(btnClose);

        Controls.Add(contentPanel);
        Controls.Add(dividerBottom);
        Controls.Add(footer);

        AcceptButton = btnClose;
        CancelButton = btnClose;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_isDark)
            NativeMethods.ApplyDarkTitleBar(Handle, dark: true);
    }

    private static void AppendHelpLine(RichTextBox rtb, string heading, string body, Color headingColor, Color bodyColor)
    {
        rtb.SelectionFont = new Font(rtb.Font, FontStyle.Bold);
        rtb.SelectionColor = headingColor;
        rtb.AppendText("• " + heading);

        rtb.SelectionFont = new Font(rtb.Font, FontStyle.Regular);
        rtb.SelectionColor = bodyColor;
        rtb.AppendText(body + Environment.NewLine + Environment.NewLine);
    }
}
