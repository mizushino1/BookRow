using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Windows.Forms;

namespace main
{
    // Code 128 (subset B) barcodes drawn with System.Drawing - no NuGet package needed.
    public static class BarcodeGenerator
    {
        // Bar/space widths for symbol values 0..106 (106 = stop). Elements alternate bar, space, bar...
        private static readonly string[] Patterns =
        {
            "212222","222122","222221","121223","121322","131222","122213","122312","132212","221213",
            "221312","231212","112232","122132","122231","113222","123122","123221","223211","221132",
            "221231","213212","223112","312131","311222","321122","321221","312212","322112","322211",
            "212123","212321","232121","111323","131123","131321","112313","132113","132311","211313",
            "231113","231311","112133","112331","132131","113123","113321","133121","313121","211331",
            "231131","213113","213311","213131","311123","311321","331121","312113","312311","332111",
            "314111","221411","431111","111224","111422","121124","121421","141122","141221","112214",
            "112412","122114","122411","142112","142211","241211","221114","413111","241112","134111",
            "111242","121142","121241","114212","124112","124211","411212","421112","421211","212141",
            "214121","412121","111143","111341","131141","114113","114311","411113","411311","113141",
            "114131","311141","411131","211412","211214","211232","2331112"
        };

        private const int StartB = 104;
        private const int Stop = 106;

        // Symbol values: start, one per character, checksum, stop.
        public static List<int> Encode(string text)
        {
            if (string.IsNullOrEmpty(text)) throw new ArgumentException("Barcode text is empty.");
            var codes = new List<int> { StartB };
            int sum = StartB;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < 32 || c > 126) throw new ArgumentException("Barcode can only contain printable ASCII characters.");
                int v = c - 32;
                codes.Add(v);
                sum += v * (i + 1);
            }
            codes.Add(sum % 103);
            codes.Add(Stop);
            return codes;
        }

        // Draws the barcode with its number under it, and an optional caption (e.g. the book title) below that.
        public static Bitmap Render(string text, string caption, int moduleWidth, int barHeight)
        {
            var codes = Encode(text);
            const int quiet = 10;                       // quiet zone (in modules) on each side
            int modules = quiet * 2;
            foreach (int c in codes)
                foreach (char w in Patterns[c]) modules += w - '0';

            bool hasCaption = !string.IsNullOrWhiteSpace(caption);
            int height = 8 + barHeight + 2 + 18 + (hasCaption ? 18 : 0) + 6;
            var bmp = new Bitmap(modules * moduleWidth, height);

            using (var g = Graphics.FromImage(bmp))
            using (var numFont = new Font("Consolas", 10f))
            using (var capFont = new Font("Segoe UI", 8.5f))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.Clear(Color.White);
                int x = quiet * moduleWidth;
                foreach (int c in codes)
                {
                    string p = Patterns[c];
                    for (int i = 0; i < p.Length; i++)
                    {
                        int w = (p[i] - '0') * moduleWidth;
                        if (i % 2 == 0) g.FillRectangle(Brushes.Black, x, 8, w, barHeight);
                        x += w;
                    }
                }
                g.DrawString(text, numFont, Brushes.Black, new RectangleF(0, 8 + barHeight + 2, bmp.Width, 18), sf);
                if (hasCaption)
                    g.DrawString(caption, capFont, Brushes.DimGray, new RectangleF(6, 8 + barHeight + 20, bmp.Width - 12, 18), sf);
            }
            return bmp;
        }
    }

    // Shows the barcode label for each copy and lets the librarian print them.
    public class BarcodeLabelForm : Form
    {
        private readonly string _title;
        private readonly List<string> _barcodes;
        private int _printIndex;

        public BarcodeLabelForm(string title, List<string> barcodes)
        {
            _title = title;
            _barcodes = barcodes;

            Text = "Barcode labels";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(720, 560);
            BackColor = Theme.Bg;
            Font = Theme.Base;

            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16), BackColor = Theme.Bg };
            foreach (var code in barcodes)
            {
                flow.Controls.Add(new PictureBox
                {
                    SizeMode = PictureBoxSizeMode.AutoSize,
                    Image = BarcodeGenerator.Render(code, title, 2, 70),
                    BorderStyle = BorderStyle.FixedSingle,
                    Margin = new Padding(0, 0, 12, 12)
                });
            }

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 66, Padding = new Padding(16, 12, 16, 8), BackColor = Theme.Bg };
            var btnPrint = new RButton("Print labels", BtnKind.Primary) { MinimumSize = new Size(150, 42), Margin = new Padding(0, 0, 10, 0) };
            btnPrint.Click += BtnPrint_Click;
            var btnClose = new Button { Text = "Close", Size = new Size(90, 42), DialogResult = DialogResult.Cancel };
            top.Controls.Add(btnPrint);
            top.Controls.Add(btnClose);
            CancelButton = btnClose;

            Controls.Add(flow);   // fill first, then the top bar
            Controls.Add(top);

            FormClosed += delegate
            {
                foreach (Control c in flow.Controls)
                {
                    var pb = c as PictureBox;
                    if (pb != null && pb.Image != null) pb.Image.Dispose();
                }
            };
        }

        private void BtnPrint_Click(object sender, EventArgs e)
        {
            _printIndex = 0;
            using (var doc = new PrintDocument())
            {
                doc.DocumentName = "BookRow barcode labels";
                doc.PrintPage += Doc_PrintPage;
                using (var dlg = new PrintPreviewDialog { Document = doc, Width = 900, Height = 700 })
                    dlg.ShowDialog(this);
            }
        }

        // Print units are 1/100 inch: 260 x 125 labels laid out in a grid on each page.
        private void Doc_PrintPage(object sender, PrintPageEventArgs e)
        {
            const int cellW = 260, cellH = 125;
            var area = e.MarginBounds;
            int cols = Math.Max(1, area.Width / cellW);
            int rows = Math.Max(1, area.Height / cellH);
            int perPage = cols * rows;

            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;

            for (int n = 0; n < perPage && _printIndex < _barcodes.Count; n++, _printIndex++)
            {
                int x = area.Left + (n % cols) * cellW;
                int y = area.Top + (n / cols) * cellH;
                using (var bmp = BarcodeGenerator.Render(_barcodes[_printIndex], _title, 3, 90))
                {
                    float scale = Math.Min((cellW - 10f) / bmp.Width, (cellH - 10f) / bmp.Height);
                    e.Graphics.DrawImage(bmp, x, y, bmp.Width * scale, bmp.Height * scale);
                }
            }
            e.HasMorePages = _printIndex < _barcodes.Count;
        }
    }
}
