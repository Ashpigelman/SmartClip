using SmartClip.Models;

namespace SmartClip.UI;

internal static class MenuThemeHelper
{
    private static readonly ToolStripProfessionalRenderer DarkRenderer = new DarkMenuRenderer();
    private static readonly ToolStripRenderer LightRenderer = new ToolStripProfessionalRenderer();

    public static bool IsDark(PopupTheme theme) =>
        theme is PopupTheme.ModernDark or PopupTheme.ClassicDark;

    public static void ApplyTo(ContextMenuStrip menu, PopupTheme theme)
    {
        bool dark = IsDark(theme);
        menu.Renderer = dark ? DarkRenderer : LightRenderer;
        menu.BackColor = dark ? Color.FromArgb(34, 34, 34) : SystemColors.Control;
        menu.ForeColor = dark ? Color.FromArgb(240, 240, 240) : SystemColors.ControlText;
        ApplyToItems(menu.Items, dark);
    }

    private static void ApplyToItems(ToolStripItemCollection items, bool dark)
    {
        Color fore = dark ? Color.FromArgb(240, 240, 240) : SystemColors.ControlText;
        Color back = dark ? Color.FromArgb(34, 34, 34) : SystemColors.Control;

        foreach (ToolStripItem item in items)
        {
            item.ForeColor = fore;
            if (item is ToolStripDropDownItem dropDown)
            {
                dropDown.DropDown.BackColor = back;
                dropDown.DropDown.ForeColor = fore;
                if (dropDown.DropDown is ToolStripDropDownMenu ddm)
                {
                    ddm.Renderer = dark ? DarkRenderer : LightRenderer;
                }
                ApplyToItems(dropDown.DropDownItems, dark);
            }
        }
    }

    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled
                ? Color.FromArgb(242, 242, 242)
                : Color.FromArgb(130, 130, 130);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Color.FromArgb(210, 210, 210);
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            var prevMode = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            var boxRect = new Rectangle(e.ImageRectangle.Left - 1, e.ImageRectangle.Top - 1, 18, 18);
            using (var bg = new SolidBrush(Color.FromArgb(38, 79, 120)))
            using (var border = new Pen(Color.FromArgb(0, 120, 215), 1f))
            {
                g.FillRectangle(bg, boxRect);
                g.DrawRectangle(border, boxRect);
            }

            using var pen = new Pen(Color.FromArgb(140, 212, 255), 2f);
            g.DrawLines(pen, new Point[]
            {
                new(boxRect.Left + 4, boxRect.Top + 9),
                new(boxRect.Left + 7, boxRect.Top + 13),
                new(boxRect.Right - 4, boxRect.Top + 5)
            });

            g.SmoothingMode = prevMode;
        }
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color MenuBorder => Color.FromArgb(68, 68, 68);
        public override Color MenuItemBorder => Color.FromArgb(0, 120, 215);
        public override Color MenuItemSelected => Color.FromArgb(56, 56, 56);
        public override Color MenuItemSelectedGradientBegin => Color.FromArgb(56, 56, 56);
        public override Color MenuItemSelectedGradientEnd => Color.FromArgb(56, 56, 56);
        public override Color ToolStripDropDownBackground => Color.FromArgb(34, 34, 34);
        public override Color ImageMarginGradientBegin => Color.FromArgb(34, 34, 34);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(34, 34, 34);
        public override Color ImageMarginGradientEnd => Color.FromArgb(34, 34, 34);
        public override Color SeparatorDark => Color.FromArgb(64, 64, 64);
        public override Color SeparatorLight => Color.FromArgb(64, 64, 64);
        public override Color CheckBackground => Color.Transparent;
        public override Color CheckSelectedBackground => Color.Transparent;
        public override Color CheckPressedBackground => Color.Transparent;
    }
}
