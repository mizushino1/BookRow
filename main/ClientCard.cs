using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace main
{
    // Draws the client's library card: a CR80-ish ID card the client can present when borrowing books.
    // Shows: Last name, First name, M.I., birthdate, date subscribed, expiration, client type, and
    // the client code as a scannable barcode.
    public static class ClientCardRenderer
    {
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
            // ---- background ----
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.White, Color.White, 90f))
                g.FillRectangle(bg, 0, 0, w, h);

            int headerH = (int)(46 * s);
            using (var path = Theme.RoundedRect(new Rectangle(0, 0, w, h), (int)(14 * s)))
            {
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

            // ---- header: logo mark + brand ----
            using (var fBrand = new Font("Segoe UI Semibold", 11f * s))
            using (var fTag = new Font("Segoe UI", 6.5f * s))
            {
                var box = new Rectangle(pad, (headerH - (int)(26 * s)) / 2, (int)(26 * s), (int)(26 * s));
                using (var bp = Theme.RoundedRect(box, (int)(7 * s)))
                using (var bb = new SolidBrush(Color.White))
                    g.FillPath(bb, bp);
                TextRenderer.DrawText(g, "B", new Font("Segoe UI Semibold", 11f * s), box, Color.FromArgb(79, 70, 229),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                var brandRect = new Rectangle(box.Right + (int)(6 * s), 0, w - box.Right - pad, headerH);
                TextRenderer.DrawText(g, "BookRow Library", fBrand, brandRect, Color.White,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                var tagRect = new Rectangle(w - (int)(90 * s), 0, (int)(80 * s), headerH);
                TextRenderer.DrawText(g, "MEMBER CARD", fTag, tagRect, Color.FromArgb(230, 230, 255),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            int y = headerH + (int)(10 * s);

            // ---- name ----
            using (var fName = new Font("Segoe UI Semibold", 11.5f * s))
            using (var fLabel = new Font("Segoe UI", 6.5f * s))
            using (var fValue = new Font("Segoe UI Semibold", 8f * s))
            {
                TextRenderer.DrawText(g, c.CardName, fName, new Rectangle(pad, y, w - 2 * pad, (int)(20 * s)), Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                y += (int)(22 * s);

                var pill = new Rectangle(pad, y, (int)(70 * s), (int)(15 * s));
                using (var pp = Theme.RoundedRect(pill, (int)(7 * s)))
                using (var pb = new SolidBrush(Theme.PrimarySoft))
                    g.FillPath(pb, pp);
                TextRenderer.DrawText(g, ClientInfo.TypeLabel(c.ClientType), fLabel, pill, Theme.Primary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                y += (int)(22 * s);

                int col1 = pad, col2 = pad + (w - 2 * pad) / 2;
                int rowH = (int)(24 * s);

                Field(g, "CLIENT CODE", c.ClientCode, fLabel, fValue, col1, y, w / 2 - pad);
                Field(g, "BIRTHDATE", c.Birthdate.HasValue ? c.Birthdate.Value.ToString("MMM dd, yyyy") : "-", fLabel, fValue, col2, y, w / 2 - pad);
                y += rowH;

                Field(g, "SUBSCRIBED", c.DateSubscribed.ToString("MMM dd, yyyy"), fLabel, fValue, col1, y, w / 2 - pad);
                Field(g, "EXPIRES", c.ExpirationDate.ToString("MMM dd, yyyy"), fLabel, fValue, col2, y, w / 2 - pad);
                y += rowH;
            }

            // ---- barcode of the client code, bottom of the card ----
            using (var bc = BarcodeGenerator.Render(c.ClientCode, null, 2, 30))
            {
                int bw = w - 2 * pad;
                float k = bw / (float)bc.Width;
                int bh = (int)(bc.Height * k);
                int by = h - bh - (int)(8 * s);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(bc, pad, by, bw, bh);
            }
        }

        private static void Field(Graphics g, string label, string value, Font fLabel, Font fValue, int x, int y, int width)
        {
            TextRenderer.DrawText(g, label, fLabel, new Rectangle(x, y, width, (int)(fLabel.Height * 1.3)), Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, string.IsNullOrWhiteSpace(value) ? "-" : value, fValue, new Rectangle(x, y + (int)(fLabel.Height * 1.3), width, (int)(fValue.Height * 1.3)), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    // Shows the card and lets the librarian print it on a standard ID-card printer (or plain paper).
    public class ClientCardForm : Form
    {
        public ClientCardForm(Client c)
        {
            Text = "Client card — " + c.FullName;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(460, 400);
            BackColor = Theme.Bg;
            Font = Theme.Base;

            var paper = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg };
            var pic = new PictureBox
            {
                SizeMode = PictureBoxSizeMode.AutoSize,
                Image = ClientCardRenderer.Render(c, 160f),
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(28, 24)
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

            Controls.Add(paper);
            Controls.Add(top);
            AcceptButton = btnClose;
            CancelButton = btnClose;

            FormClosed += delegate { if (pic.Image != null) pic.Image.Dispose(); };
        }
    }
}