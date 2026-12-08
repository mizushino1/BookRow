using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace main
{
    // Small easing helper: moves Value toward Target a bit every 15 ms (gives the smooth hover/focus effects)
    public class Tween : IDisposable
    {
        private readonly Timer _timer = new Timer { Interval = 15 };
        private readonly Action _onChange;
        public float Value { get; private set; }
        public float Target { get; private set; }

        public Tween(Action onChange)
        {
            _onChange = onChange;
            _timer.Tick += Tick;
        }

        public void To(float target)
        {
            Target = target;
            if (!_timer.Enabled) _timer.Start();
        }

        public void Set(float v)
        {
            Value = Target = v;
            _timer.Stop();
            _onChange();
        }

        private void Tick(object s, EventArgs e)
        {
            float d = Target - Value;
            if (Math.Abs(d) < 0.02f) { Value = Target; _timer.Stop(); }
            else Value += d * 0.22f;
            _onChange();
        }

        public void Dispose() { _timer.Stop(); _timer.Dispose(); }
    }

    // ---------------- Card ----------------
    public class Card : Panel
    {
        public int Radius = 16;

        public Card()
        {
            BackColor = Theme.Surface;
            Padding = new Padding(24);
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Theme.RoundedRect(r, Radius))
            using (var outside = new GraphicsPath(FillMode.Alternate))
            {
                outside.AddRectangle(new Rectangle(-1, -1, Width + 2, Height + 2));
                outside.AddPath(path, false);
                using (var bg = new SolidBrush(Theme.Bg)) g.FillPath(bg, outside);
                using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, path);
            }
        }
    }

    // ---------------- Button ----------------
    public enum BtnKind { Primary, Secondary, Ghost, Nav }

    public class RButton : Control
    {
        private readonly Tween _hover, _press, _act;
        private bool _active;
        private readonly BtnKind _kind;
        public int Radius = 12;

        public RButton(string text, BtnKind kind)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            _hover = new Tween(delegate { Invalidate(); });
            _press = new Tween(delegate { Invalidate(); });
            _act = new Tween(delegate { Invalidate(); });
            _kind = kind;
            Text = text;
            Font = Theme.Semibold;
            Cursor = Cursors.Hand;
            AutoSize = true;
            MinimumSize = new Size(88, 44);
            Padding = new Padding(20, 0, 20, 0);
        }

        public bool Active
        {
            get { return _active; }
            set { _active = value; _act.To(value ? 1f : 0f); }
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size s = TextRenderer.MeasureText(Text, Font);
            return new Size(Math.Max(MinimumSize.Width, s.Width + Padding.Horizontal), Math.Max(MinimumSize.Height, s.Height + 18));
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
            if (AutoSize && Parent != null) Parent.PerformLayout(this, "Text");
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover.To(1f); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover.To(0f); _press.To(0f); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) _press.To(1f); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _press.To(0f); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color parent = Theme.EffectiveBack(Parent);
            g.Clear(parent);

            float h = _hover.Value, p = _press.Value, a = _act.Value;
            Color fill, fore, border = Color.Transparent;
            switch (_kind)
            {
                case BtnKind.Primary:
                    fill = Theme.Lerp(Theme.Lerp(Theme.Primary, Theme.PrimaryHover, h), Theme.PrimaryDark, p);
                    fore = Color.White;
                    break;
                case BtnKind.Secondary:
                    fill = Theme.Lerp(Theme.Surface, Theme.Hover, Math.Max(h, p));
                    fore = Theme.Text;
                    border = Theme.Lerp(Theme.Border, Theme.BorderStrong, h);
                    break;
                case BtnKind.Ghost:
                    fill = Theme.Lerp(parent, Theme.Hover, Math.Max(h, p));
                    fore = Theme.Lerp(Theme.Muted, Theme.Text, h);
                    break;
                default: // Nav
                    fill = Theme.Lerp(parent, Theme.Hover, h);
                    fore = Theme.Lerp(Theme.Muted, Theme.Text, h);
                    fill = Theme.Lerp(fill, Theme.PrimarySoft, a);
                    fore = Theme.Lerp(fore, Theme.Primary, a);
                    break;
            }
            if (!Enabled)
            {
                fill = Theme.Lerp(fill, parent, 0.55f);
                fore = Theme.Lerp(fore, parent, 0.45f);
            }

            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Theme.RoundedRect(r, Radius))
            {
                using (var br = new SolidBrush(fill)) g.FillPath(br, path);
                if (border != Color.Transparent) using (var pen = new Pen(border)) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _hover.Dispose(); _press.Dispose(); _act.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // ---------------- Text input (rounded, animated focus ring) ----------------
    public class InputBox : Control
    {
        private readonly TextBox _tb = new TextBox();
        private readonly Tween _focus, _hover;

        public new event KeyEventHandler KeyDown { add { _tb.KeyDown += value; } remove { _tb.KeyDown -= value; } }

        public InputBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _focus = new Tween(delegate { Invalidate(); });
            _hover = new Tween(delegate { Invalidate(); });

            _tb.BorderStyle = BorderStyle.None;
            _tb.Font = Theme.Base;
            _tb.BackColor = Theme.Surface;
            _tb.ForeColor = Theme.Text;
            _tb.GotFocus += delegate { _focus.To(1f); };
            _tb.LostFocus += delegate { _focus.To(0f); };
            _tb.TextChanged += (s, e) => { if (_numbersOnly && !_sanitizing && Sanitize()) return; OnTextChanged(e); };
            _tb.KeyPress += OnInnerKeyPress;
            _tb.MouseEnter += delegate { UpdateHover(); };
            _tb.MouseLeave += delegate { UpdateHover(); };
            Controls.Add(_tb);

            Padding = new Padding(18, 0, 18, 0);
            Size = new Size(200, 46);
            MinimumSize = new Size(0, 46);
            MaximumSize = new Size(0, 46);
        }

        public override string Text { get { return _tb.Text; } set { _tb.Text = value; } }
        public bool UseSystemPasswordChar { get { return _tb.UseSystemPasswordChar; } set { _tb.UseSystemPasswordChar = value; } }
        public int MaxLength { get { return _tb.MaxLength; } set { _tb.MaxLength = value; } }

        // NumbersOnly: the box only accepts the digits 0-9 (typing and pasting). AllowDecimal also allows one "." with up to 2 decimals.
        private bool _numbersOnly, _allowDecimal, _sanitizing;
        public bool NumbersOnly { get { return _numbersOnly; } set { _numbersOnly = value; } }
        public bool AllowDecimal { get { return _allowDecimal; } set { _allowDecimal = value; } }

        private void OnInnerKeyPress(object sender, KeyPressEventArgs e)
        {
            if (!_numbersOnly || char.IsControl(e.KeyChar)) return;
            char ch = e.KeyChar;
            if (ch >= '0' && ch <= '9') return;
            if (ch == '.' && _allowDecimal && (_tb.Text.IndexOf('.') < 0 || _tb.SelectedText.IndexOf('.') >= 0)) return;
            e.Handled = true;
        }

        // Strips anything that isn't allowed (for example pasted text). Returns true when it changed the text.
        private bool Sanitize()
        {
            string t = _tb.Text;
            var sb = new System.Text.StringBuilder();
            bool dot = false; int decimals = 0;
            foreach (char ch in t)
            {
                if (ch >= '0' && ch <= '9')
                {
                    if (dot) { if (decimals >= 2) continue; decimals++; }
                    sb.Append(ch);
                }
                else if (ch == '.' && _allowDecimal && !dot) { dot = true; sb.Append(ch); }
            }
            string clean = sb.ToString();
            if (clean == t) return false;
            int pos = _tb.SelectionStart - (t.Length - clean.Length);
            _sanitizing = true;
            try { _tb.Text = clean; _tb.SelectionStart = Math.Max(0, Math.Min(pos, clean.Length)); }
            finally { _sanitizing = false; }
            return true;
        }
        public void SetPlaceholder(string text) { Theme.Placeholder(_tb, text); }
        public void Clear() { _tb.Clear(); }
        public void SelectAll() { _tb.SelectAll(); }
        public new bool Focus() { return _tb.Focus(); }

        public override Size GetPreferredSize(Size proposedSize) { return new Size(200, 46); }

        private void UpdateHover()
        {
            bool inside = IsHandleCreated && ClientRectangle.Contains(PointToClient(Cursor.Position));
            _hover.To(inside ? 1f : 0f);
        }

        private void LayoutInner()
        {
            _tb.Left = Padding.Left;
            _tb.Width = Math.Max(10, Width - Padding.Horizontal);
            _tb.Top = Math.Max(0, (Height - _tb.Height) / 2);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutInner(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); LayoutInner(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); UpdateHover(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); UpdateHover(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _tb.Focus(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.EffectiveBack(Parent));

            var r = new Rectangle(3, 3, Width - 7, Height - 7);
            using (var path = Theme.RoundedRect(r, 11))
            {
                if (_focus.Value > 0.02f)
                    using (var ring = new Pen(Color.FromArgb((int)(70 * _focus.Value), Theme.Primary), 6f)) g.DrawPath(ring, path);
                using (var br = new SolidBrush(Theme.Surface)) g.FillPath(br, path);
                Color border = Theme.Lerp(Theme.Lerp(Theme.Border, Theme.BorderStrong, _hover.Value), Theme.Primary, _focus.Value);
                using (var pen = new Pen(border, 1.4f)) g.DrawPath(pen, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _focus.Dispose(); _hover.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // ---------------- Dropdown ----------------
    public class SelectBox : Control
    {
        public event EventHandler SelectedIndexChanged;
        public readonly List<object> Items = new List<object>();

        private readonly Tween _hover, _focus;
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();
        private int _selected = -1;
        private DateTime _closedAt = DateTime.MinValue;
        public string Placeholder = "Select";

        public SelectBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _hover = new Tween(delegate { Invalidate(); });
            _focus = new Tween(delegate { Invalidate(); });
            Size = new Size(180, 46);
            MinimumSize = new Size(0, 46);
            MaximumSize = new Size(0, 46);
            Cursor = Cursors.Hand;
            Font = Theme.Base;

            _menu.ShowImageMargin = false;
            _menu.Font = Theme.Base;
            _menu.Renderer = new ToolStripProfessionalRenderer(new ModernColors()) { RoundedEdges = false };
            _menu.Padding = new Padding(4);
            _menu.Opened += delegate { _focus.To(1f); };
            _menu.Closed += delegate { _focus.To(0f); _closedAt = DateTime.Now; };
        }

        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                if (value == _selected) return;
                _selected = value;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public object SelectedItem { get { return _selected >= 0 && _selected < Items.Count ? Items[_selected] : null; } }

        public override Size GetPreferredSize(Size proposedSize) { return new Size(180, 46); }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover.To(1f); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover.To(0f); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || (DateTime.Now - _closedAt).TotalMilliseconds < 250) return;
            if (Items.Count == 0) return;

            _menu.Items.Clear();
            _menu.MinimumSize = new Size(Width, 0);
            for (int i = 0; i < Items.Count; i++)
            {
                int idx = i;
                var mi = new ToolStripMenuItem(Items[i].ToString())
                {
                    Padding = new Padding(6, 7, 6, 7),
                    Font = i == _selected ? Theme.Semibold : Theme.Base
                };
                mi.Click += delegate { SelectedIndex = idx; };
                _menu.Items.Add(mi);
            }
            _menu.Show(this, new Point(0, Height + 4));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.EffectiveBack(Parent));

            var r = new Rectangle(3, 3, Width - 7, Height - 7);
            using (var path = Theme.RoundedRect(r, 11))
            {
                if (_focus.Value > 0.02f)
                    using (var ring = new Pen(Color.FromArgb((int)(70 * _focus.Value), Theme.Primary), 6f)) g.DrawPath(ring, path);
                using (var br = new SolidBrush(Theme.Surface)) g.FillPath(br, path);
                Color border = Theme.Lerp(Theme.Lerp(Theme.Border, Theme.BorderStrong, _hover.Value), Theme.Primary, _focus.Value);
                using (var pen = new Pen(border, 1.4f)) g.DrawPath(pen, path);
            }

            string text = SelectedItem != null ? SelectedItem.ToString() : Placeholder;
            Color fore = SelectedItem != null ? Theme.Text : Theme.Muted;
            TextRenderer.DrawText(g, text, Font, new Rectangle(18, 0, Width - 52, Height), fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            int cx = Width - 28, cy = Height / 2;
            using (var pen = new Pen(Theme.Muted, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new Point(cx - 5, cy - 2), new Point(cx, cy + 3), new Point(cx + 5, cy - 2) });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _hover.Dispose(); _focus.Dispose(); _menu.Dispose(); }
            base.Dispose(disposing);
        }
    }

    internal class ModernColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.PrimarySoft; } }
        public override Color MenuItemSelected { get { return Theme.PrimarySoft; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.PrimarySoft; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.PrimarySoft; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
    }

    // ---------------- Switch ----------------
    public class Toggle : Control
    {
        public event EventHandler CheckedChanged;
        private readonly Tween _t;
        private bool _checked;

        public Toggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _t = new Tween(delegate { Invalidate(); });
            Cursor = Cursors.Hand;
            Font = Theme.Base;
            AutoSize = true;
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                _t.To(value ? 1f : 0f);
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            return new Size(42 + 12 + TextRenderer.MeasureText(Text, Font).Width + 6, 32);
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.EffectiveBack(Parent));

            int w = 42, h = 24, y = (Height - h) / 2;
            var track = new Rectangle(1, y, w, h);
            using (var path = Theme.RoundedRect(track, h / 2))
            using (var br = new SolidBrush(Theme.Lerp(Theme.BorderStrong, Theme.Primary, _t.Value)))
                g.FillPath(br, path);

            int knob = h - 6;
            int kx = track.X + 3 + (int)((w - knob - 6) * _t.Value);
            using (var br = new SolidBrush(Color.White)) g.FillEllipse(br, kx, y + 3, knob, knob);

            TextRenderer.DrawText(g, Text, Font, new Rectangle(w + 12, 0, Math.Max(10, Width - w - 12), Height), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing) { if (disposing) _t.Dispose(); base.Dispose(disposing); }
    }

    // ---------------- Avatar circle ----------------
    public class Avatar : Control
    {
        private string _initial = "?";
        private Color _fill = Theme.Primary;

        public Avatar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(40, 40);
            MinimumSize = new Size(40, 40);
            Font = Theme.Semibold;
        }

        public string Initial { get { return _initial; } set { _initial = string.IsNullOrEmpty(value) ? "?" : value.Substring(0, 1).ToUpperInvariant(); Invalidate(); } }
        public Color FillColor { get { return _fill; } set { _fill = value; Invalidate(); } }
        public override Size GetPreferredSize(Size proposedSize) { return new Size(40, 40); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.EffectiveBack(Parent));
            using (var br = new SolidBrush(_fill)) g.FillEllipse(br, 1, 1, Width - 3, Height - 3);
            TextRenderer.DrawText(g, _initial, Font, ClientRectangle, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // ---------------- Logo + name ----------------
    public class BrandMark : Control
    {
        public Color TextColor = Theme.Text;

        // The BookRow icon ships as an image asset (Assets\bookrow_logo.png, copied next to the .exe)
        // instead of being drawn with GDI+, so it can carry its own artwork.
        private static readonly Image _icon = LoadIcon();

        private static Image LoadIcon()
        {
            try
            {
                string p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "bookrow_logo.png");
                if (!System.IO.File.Exists(p)) return null;
                using (var fs = new System.IO.FileStream(p, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read))
                using (var img = Image.FromStream(fs))
                    return new Bitmap(img);
            }
            catch { return null; }
        }

        public BrandMark()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(150, 44);
            MinimumSize = new Size(150, 44);
        }

        public override Size GetPreferredSize(Size proposedSize) { return new Size(150, 44); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (BackColor.A != 0) g.Clear(BackColor);
            var box = new Rectangle(0, 5, 34, 34);

            if (_icon != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(_icon, box);
            }
            else
            {
                using (var path = Theme.RoundedRect(box, 10))
                using (var br = new LinearGradientBrush(box, Theme.Primary, Color.FromArgb(124, 58, 237), 45f))
                    g.FillPath(br, path);
                TextRenderer.DrawText(g, "B", Theme.Heading, box, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            // Measure "BookRow" as one word and "Row" on its own; "Row" starts where the full word minus "Row" ends.
            // (Measuring "Book" alone adds trailing padding, which left a visible gap between the two words.)
            const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            var huge = new Size(int.MaxValue, Height);
            int fullW = TextRenderer.MeasureText(g, "BookRow", Theme.Brand, huge, flags).Width;
            int rowW = TextRenderer.MeasureText(g, "Row", Theme.Brand, huge, flags).Width;
            int rowX = 44 + fullW - rowW;

            TextRenderer.DrawText(g, "Book", Theme.Brand, new Rectangle(44, 0, Width - 44, Height), TextColor, flags);
            TextRenderer.DrawText(g, "Row", Theme.Brand, new Rectangle(rowX, 0, Math.Max(1, Width - rowX), Height), Theme.Primary, flags);
        }
    }

    // ---------------- Gradient panel (login hero) ----------------
    public class GradientPanel : Panel
    {
        public GradientPanel() { DoubleBuffered = true; ResizeRedraw = true; }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            var g = e.Graphics;
            using (var br = new LinearGradientBrush(ClientRectangle, Color.FromArgb(67, 56, 202), Color.FromArgb(124, 58, 237), 55f))
                g.FillRectangle(br, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b1 = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
            {
                g.FillEllipse(b1, Width - 280, -140, 440, 440);
                g.FillEllipse(b1, -150, Height - 230, 380, 380);
            }
            using (var b2 = new SolidBrush(Color.FromArgb(16, 255, 255, 255)))
                g.FillEllipse(b2, Width / 2, Height / 2 + 40, 220, 220);
        }
    }

    // ---------------- Inline message (error / success) ----------------
    public class AlertLabel : Label
    {
        public AlertLabel()
        {
            AutoSize = true;
            Font = Theme.Small;
            Padding = new Padding(12, 8, 12, 8);
            Margin = new Padding(0, 10, 0, 0);
            Visible = false;
        }

        public void ShowMessage(string message, bool ok)
        {
            Text = message;
            ForeColor = ok ? Theme.Success : Theme.Danger;
            BackColor = ok ? Theme.SuccessSoft : Theme.DangerSoft;
            Visible = true;
        }

        public void Clear() { Text = ""; Visible = false; }
    }
}