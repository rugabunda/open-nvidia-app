using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenNvidia.App.Theming;

/// <summary>Applies the app's dark/light palette to the WinForms tray context menu.</summary>
public static class TrayMenuTheme
{
    private static readonly Font MenuFont = new("Segoe UI", 9F);

    public static void Apply(ContextMenuStrip menu, bool dark)
    {
        Color background = dark ? Color.FromArgb(0x1B, 0x1B, 0x1B) : Color.White;
        Color border = dark ? Color.FromArgb(0x2F, 0x2F, 0x2F) : Color.FromArgb(0xE5, 0xE7, 0xEB);
        Color ink = dark ? Color.FromArgb(0xEC, 0xEC, 0xEC) : Color.FromArgb(0x11, 0x18, 0x27);
        Color muted = dark ? Color.FromArgb(0x9B, 0x9B, 0x9B) : Color.FromArgb(0x6B, 0x72, 0x80);
        Color hover = dark ? Color.FromArgb(0x36, 0x36, 0x36) : Color.FromArgb(0xF3, 0xF4, 0xF6);

        menu.BackColor = background;
        menu.ForeColor = ink;
        menu.Font = MenuFont;
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = false;
        menu.Padding = new Padding(4);
        menu.Renderer = new TrayMenuRenderer(background, border, ink, muted, hover);
        foreach (ToolStripItem item in menu.Items)
        {
            item.ForeColor = ink;
            item.BackColor = Color.Transparent;
        }
        menu.Refresh();
    }

    private sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Color _background;
        private readonly Color _border;
        private readonly Color _ink;
        private readonly Color _muted;
        private readonly Color _hover;

        public TrayMenuRenderer(Color background, Color border, Color ink, Color muted, Color hover)
            : base(new ProfessionalColorTable())
        {
            RoundedEdges = false;
            _background = background;
            _border = border;
            _ink = ink;
            _muted = muted;
            _hover = hover;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(_background);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var rect = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using var pen = new Pen(_border);
            e.Graphics.DrawRectangle(pen, rect);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled)
                return;
            var rect = new Rectangle(3, 1, e.Item.Width - 7, e.Item.Height - 3);
            if (rect.Width <= 0 || rect.Height <= 0)
                return;
            Graphics g = e.Graphics;
            SmoothingMode previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using GraphicsPath path = RoundedRect(rect, 4);
            using var brush = new SolidBrush(_hover);
            g.FillPath(brush, path);
            g.SmoothingMode = previous;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? _ink : _muted;
            base.OnRenderItemText(e);
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int diameter = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
