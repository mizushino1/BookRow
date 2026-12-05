using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace main
{
    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(244, 245, 249);
        public static readonly Color Surface = Color.White;
        public static readonly Color Hover = Color.FromArgb(241, 245, 249);
        public static readonly Color Text = Color.FromArgb(15, 23, 42);
        public static readonly Color Muted = Color.FromArgb(100, 116, 139);
        public static readonly Color Border = Color.FromArgb(226, 232, 240);
        public static readonly Color BorderStrong = Color.FromArgb(203, 213, 225);
        public static readonly Color Primary = Color.FromArgb(79, 70, 229);
        public static readonly Color PrimaryHover = Color.FromArgb(67, 56, 202);
        public static readonly Color PrimaryDark = Color.FromArgb(55, 48, 163);
        public static readonly Color PrimarySoft = Color.FromArgb(238, 242, 255);
        public static readonly Color Success = Color.FromArgb(22, 128, 61);
        public static readonly Color SuccessSoft = Color.FromArgb(220, 252, 231);
        public static readonly Color Danger = Color.FromArgb(185, 28, 28);
        public static readonly Color DangerSoft = Color.FromArgb(254, 226, 226);

        public static readonly Font Base = new Font("Segoe UI", 10F);
        public static readonly Font Small = new Font("Segoe UI", 9F);
        public static readonly Font Semibold = new Font("Segoe UI Semibold", 10F);
        public static readonly Font Heading = new Font("Segoe UI Semibold", 13F);
        public static readonly Font Title = new Font("Segoe UI Semibold", 22F);
        public static readonly Font Brand = new Font("Segoe UI Semibold", 15F);

        // ---- helpers ----
        public static Color Lerp(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f; if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static Color EffectiveBack(Control c)
        {
            while (c != null && c.BackColor.A == 0) c = c.Parent;
            return c == null ? Bg : c.BackColor;
        }

        public static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---- labels ----
        public static Label Caption(string text)
        {
            return new Label { Text = text, Font = Semibold, ForeColor = Text, AutoSize = true, Margin = new Padding(0, 10, 0, 6) };
        }

        public static Label HeadingLabel(string text)
        {
            return new Label { Text = text, Font = Heading, ForeColor = Text, AutoSize = true, Margin = new Padding(0, 0, 0, 2) };
        }

        public static Label MutedLabel(string text)
        {
            return new Label { Text = text, Font = Base, ForeColor = Muted, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
        }

        // ---- placeholder text for a TextBox ----
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, string lParam);

        public static void Placeholder(TextBox t, string text)
        {
            Action set = delegate { SendMessage(t.Handle, 0x1501, 1, text); };   // EM_SETCUEBANNER
            t.HandleCreated += delegate { set(); };
            if (t.IsHandleCreated) set();
        }

        // ---- grid ----
        public static void StyleGrid(DataGridView g)
        {
            g.BackgroundColor = Surface;
            g.BorderStyle = BorderStyle.None;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.GridColor = Color.FromArgb(241, 245, 249);
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            g.ColumnHeadersHeight = 44;
            g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);
            g.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
            g.ColumnHeadersDefaultCellStyle.Font = Semibold;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(248, 250, 252);
            g.ColumnHeadersDefaultCellStyle.SelectionForeColor = Muted;
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(10, 0, 0, 0);
            g.DefaultCellStyle.Font = Base;
            g.DefaultCellStyle.ForeColor = Text;
            g.DefaultCellStyle.BackColor = Surface;
            g.DefaultCellStyle.SelectionBackColor = PrimarySoft;
            g.DefaultCellStyle.SelectionForeColor = Text;
            g.DefaultCellStyle.Padding = new Padding(10, 0, 8, 0);
            g.RowHeadersVisible = false;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.AllowUserToResizeRows = false;
            g.ReadOnly = true;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.RowTemplate.Height = 46;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            g.CellMouseEnter += (s, e) => { if (e.RowIndex >= 0) g.Rows[e.RowIndex].DefaultCellStyle.BackColor = Hover; };
            g.CellMouseLeave += (s, e) => { if (e.RowIndex >= 0 && e.RowIndex < g.Rows.Count) g.Rows[e.RowIndex].DefaultCellStyle.BackColor = Surface; };
        }
    }
}