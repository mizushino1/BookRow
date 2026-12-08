using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace main
{
    // Draws the client's library card: a CR80-ish ID card the client can present when borrowing books.
    // Shows: Last name, First name, birthdate, date subscribed, expiration, client type, and
    // the client code as a scannable barcode.
    public static class ClientCardRenderer
    {
        // Logo lives in "Assets\bookrow_logo.png" next to the .exe (copied there by the project file).
        private static Image _logo;
        private static bool _logoTried;

        private static Image Logo
        {
            get
            {
                if (!_logoTried)
                {
                    _logoTried = true;
                    try
                    {
                        string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "bookrow_logo.png");
                        if (File.Exists(p))
                        {
                            using (var ms = new MemoryStream(File.ReadAllBytes(p)))
                            using (var img = Image.FromStream(ms))
                                _logo = new Bitmap(img);
                        }
                    }
                    catch { _logo = null; }
                }
                return _logo;
            }
        }

        // Standard ID card proportions (CR80: 3.375in x 2.125in) at the given pixels-per-inch.
        public static Bitmap Render(Client c, float ppi)
        {
            int w = (int)(3.375f * ppi);
            int h = (int)(2.125f * ppi);
            var bmp = new Bitmap(w, h);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                Draw(g, c, w, h, ppi / 96f);
            }
            return bmp;
        }

        private static void Draw(Graphics g, Client c, int w, int h, float s)
        {
            int headerH = (int)(46 * s);

            // ---- card body (rounded, transparent outside the corners), header band and border ----
            using (var path = Theme.RoundedRect(new Rectangle(0, 0, w - 1, h - 1), (int)(14 * s)))
            {
                g.FillPath(Brushes.White, path);

                using (var clip = new Region(path))
                {
                    var old = g.Clip;
                    g.Clip = clip;
                    using (var headerBrush = new LinearGradientBrush(new Rectangle(0, 0, w, headerH), Color.FromArgb(67, 56, 202), Color.FromArgb(124, 58, 237), 0f))
                        g.FillRectangle(headerBrush, 0, 0, w, headerH);
                    g.Clip = old;
                }
                using (var pen = new Pen(Theme.Border, s)) g.DrawPath(pen, path);
            }

            int pad = (int)(14 * s);

            // ---- header: logo + brand ----
            using (var fBrand = new Font("Segoe UI Semibold", 11f * s))
            using (var fTag = new Font("Segoe UI", 6.5f * s))
            {
                int size = (int)(32 * s);
                var box = new Rectangle(pad, (headerH - size) / 2, size, size);
                DrawLogo(g, box, s);

                var brandRect = new Rectangle(box.Right + (int)(8 * s), 0, w - box.Right - pad, headerH);
                TextRenderer.DrawText(g, "BookRow Library", fBrand, brandRect, Color.White,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                var tagRect = new Rectangle(w - (int)(90 * s), 0, (int)(80 * s), headerH);
                TextRenderer.DrawText(g, "MEMBER CARD", fTag, tagRect, Color.FromArgb(230, 230, 255),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            int y = headerH + (int)(8 * s);

            // ---- name, type, fields ----
            using (var fName = new Font("Segoe UI Semibold", 11f * s))
            using (var fLabel = new Font("Segoe UI", 6f * s))
            using (var fValue = new Font("Segoe UI Semibold", 7.5f * s))
            {
                TextRenderer.DrawText(g, c.CardName, fName, new Rectangle(pad, y, w - 2 * pad, (int)(20 * s)), Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                y += (int)(21 * s);

                var pill = new Rectangle(pad, y, (int)(66 * s), (int)(14 * s));
                using (var pp = Theme.RoundedRect(pill, (int)(7 * s)))
                using (var pb = new SolidBrush(Theme.PrimarySoft))
                    g.FillPath(pb, pp);
                TextRenderer.DrawText(g, ClientInfo.TypeLabel(c.ClientType), fLabel, pill, Theme.Primary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                y += (int)(19 * s);

                int col1 = pad, col2 = pad + (w - 2 * pad) / 2;
                int rowH = (int)(28 * s);
                int colW = w / 2 - pad;

                Field(g, "CLIENT CODE", c.ClientCode, fLabel, fValue, col1, y, colW);
                Field(g, "BIRTHDATE", c.Birthdate.HasValue ? c.Birthdate.Value.ToString("MMM dd, yyyy") : "-", fLabel, fValue, col2, y, colW);
                y += rowH;

                Field(g, "SUBSCRIBED", c.DateSubscribed.ToString("MMM dd, yyyy"), fLabel, fValue, col1, y, colW);
                Field(g, "EXPIRES", c.ExpirationDate.ToString("MMM dd, yyyy"), fLabel, fValue, col2, y, colW);
                y += rowH;
            }

            // ---- barcode of the client code, bottom of the card (never taller than the space left) ----
            int avail = h - y - (int)(6 * s);
            if (avail > 0)
            {
                using (var bc = BarcodeGenerator.Render(c.ClientCode, null, 2, 24))
                {
                    float k = Math.Min((w - 2 * pad) / (float)bc.Width, avail / (float)bc.Height);
                    int bw = (int)(bc.Width * k), bh = (int)(bc.Height * k);
                    int bx = (w - bw) / 2;
                    int by = h - bh - (int)(4 * s);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bc, bx, by, bw, bh);
                }
            }
        }

        // Draws the BookRow logo with rounded corners (the PNG has a white background around its rounded square).
        // Falls back to the old white "B" badge if the file is missing.
        private static void DrawLogo(Graphics g, Rectangle box, float s)
        {
            var logo = Logo;
            if (logo == null)
            {
                using (var bp = Theme.RoundedRect(box, (int)(7 * s)))
                using (var bb = new SolidBrush(Color.White))
                    g.FillPath(bb, bp);
                using (var f = new Font("Segoe UI Semibold", 11f * s))
                    TextRenderer.DrawText(g, "B", f, box, Color.FromArgb(79, 70, 229),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                return;
            }

            int sz = box.Width;
            using (var scaled = new Bitmap(sz, sz))
            {
                using (var sg = Graphics.FromImage(scaled))
                {
                    sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    // draw 1px oversize so no white fringe survives at the edges
                    sg.DrawImage(logo, -1, -1, sz + 2, sz + 2);
                }
                using (var tb = new TextureBrush(scaled))
                using (var lp = Theme.RoundedRect(box, (int)(sz * 0.2f)))
                {
                    tb.WrapMode = WrapMode.Clamp;
                    tb.TranslateTransform(box.X, box.Y);
                    g.FillPath(tb, lp);
                    using (var ring = new Pen(Color.FromArgb(200, 255, 255, 255), Math.Max(1f, s)))
                        g.DrawPath(ring, lp);
                }
            }
        }

        private static void Field(Graphics g, string label, string value, Font fLabel, Font fValue, int x, int y, int width)
        {
            int lh = (int)(fLabel.Height * 1.1);
            TextRenderer.DrawText(g, label, fLabel, new Rectangle(x, y, width, lh), Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, string.IsNullOrWhiteSpace(value) ? "-" : value, fValue, new Rectangle(x, y + lh, width, fValue.Height + 2), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    // Shows the card (resizable, the card scales to fit) and lets the librarian print it.
    public class ClientCardForm : Form
    {
        public ClientCardForm(Client c)
        {
            Text = "Client card — " + c.FullName;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true; MinimizeBox = false; ShowInTaskbar = false;
            SizeGripStyle = SizeGripStyle.Show;
            ClientSize = new Size(920, 680);
            MinimumSize = new Size(560, 460);
            BackColor = Theme.Bg;
            Font = Theme.Base;

            var paper = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28), BackColor = Theme.Bg };
            var pic = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,          // always fits the window, keeps the card's proportions
                Image = ClientCardRenderer.Render(c, 400f),  // rendered large so it stays sharp when enlarged
                BackColor = Color.Transparent
            };
            paper.Controls.Add(pic);

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 66, Padding = new Padding(16, 12, 16, 8), BackColor = Theme.Bg };
            var btnPrint = new RButton("Print card", BtnKind.Primary) { MinimumSize = new Size(140, 42), Margin = new Padding(0, 0, 10, 0) };
            btnPrint.Click += delegate
            {
                using (var doc = new PrintDocument())
                {
                    doc.DocumentName = "BookRow client card — " + c.ClientCode;
                    doc.PrintPage += (s, e) =>
                    {
                        using (var bmp = ClientCardRenderer.Render(c, 300f))
                        {
                            float k = 3.375f * 100f / bmp.Width;   // print at actual card size (hundredths of an inch)
                            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            e.Graphics.DrawImage(bmp, e.MarginBounds.Left, e.MarginBounds.Top, bmp.Width * k, bmp.Height * k);
                        }
                        e.HasMorePages = false;
                    };
                    using (var dlg = new PrintPreviewDialog { Document = doc, Width = 900, Height = 700 })
                        dlg.ShowDialog(this);
                }
            };
            var btnClose = new Button { Text = "Close", Size = new Size(90, 42), DialogResult = DialogResult.Cancel };
            top.Controls.Add(btnPrint);
            top.Controls.Add(btnClose);

            Controls.Add(paper);   // fill first, then the top bar
            Controls.Add(top);
            AcceptButton = btnClose;
            CancelButton = btnClose;

            FormClosed += delegate { if (pic.Image != null) pic.Image.Dispose(); };
        }
    }
}