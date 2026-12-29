using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DisplayControl
{
    // The tray's right-click menu in the Windows 11 style: rounded, roomy, light or dark with Windows.
    class TrayMenu : ContextMenuStrip
    {
        public TrayMenu()
        {
            Renderer = new Fluent();
            Font = new Font("Segoe UI", 9.5f);
            ShowImageMargin = false;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Ui.Set(Handle, Native.DwmCorners, 2 /* round */);
        }

        protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
        {
            BackColor = Theme.Card;
            base.OnOpening(e);
            float k = DeviceDpi / 96f;
            foreach (ToolStripItem i in Items)
            {
                i.ForeColor = Theme.Text;
                if (!(i is ToolStripSeparator)) i.Padding = new Padding((int)(4 * k), (int)(5 * k), (int)(4 * k), (int)(5 * k));
            }
        }

        class Fluent : ToolStripProfessionalRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Theme.Card); }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }   // Windows draws the rounded one

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                float k = e.ToolStrip.DeviceDpi / 96f;
                var r = new RectangleF(4 * k, 1 * k, e.Item.Width - 8 * k, e.Item.Height - 2 * k);
                float d = 8 * k;
                using (var path = new GraphicsPath())
                using (var b = new SolidBrush(Theme.Hover))
                {
                    path.AddArc(r.Left, r.Top, d, d, 180, 90);
                    path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
                    path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                    path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
                    path.CloseFigure();
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.FillPath(b, path);
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Muted;
                base.OnRenderItemText(e);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 0, y, e.Item.Width, y);
            }
        }
    }
}
