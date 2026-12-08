using System;
using System.Collections.Generic;
using System.IO;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Image = System.Drawing.Image;
using Bitmap = System.Drawing.Bitmap;

namespace main
{
    // ---------- Report data (built by ActivityPanel, drawn by ReportPdf) ----------
    public class ReportSection
    {
        public string Heading;
        public string[] Header;                 // null = simple label/value rows
        public double[] Widths = { 0.65, 0.35 };
        public string Align = "LR";             // one letter per column: L or R
        public List<string[]> Rows = new List<string[]>();
        public HashSet<int> BoldRows = new HashSet<int>();
        public string Note;                     // shown when there are no rows
    }

    public class ReportData
    {
        public string Title, Period, Generated;
        public List<string[]> Highlights = new List<string[]>();   // {label, value} tiles on page 1
        public List<ReportSection> Sections = new List<ReportSection>();
    }

    // ---------- PDF writer ----------
    public static class ReportPdf
    {
        public static void Save(ReportData data, string path)
        {
            new Renderer(data).Run(path);
        }

        private class Renderer
        {
            // Change Accent to match the BookRow brand colour.
            private static readonly XColor Accent = XColor.FromArgb(37, 99, 235);
            private static readonly XColor Ink = XColor.FromArgb(31, 41, 55);
            private static readonly XColor Muted = XColor.FromArgb(107, 114, 128);
            private static readonly XColor Rule = XColor.FromArgb(229, 231, 235);
            private static readonly XColor Band = XColor.FromArgb(243, 244, 246);

            private const double PageW = 595, PageH = 842, M = 48, CW = PageW - 2 * M;
            private const double Bottom = PageH - 60, RowH = 20;

            private readonly ReportData data;
            private PdfDocument doc;
            private PdfPage page;
            private XGraphics gfx;
            private XImage logo;
            private double logoAspect;
            private double y;
            private int pageNo;

            private XFont fTitle, fSub, fHead, fBody, fBold, fSmall, fBig, fBrand;

            public Renderer(ReportData d) { data = d; }

            public void Run(string path)
            {
                fTitle = new XFont("Arial", 17, XFontStyle.Bold);
                fSub = new XFont("Arial", 10, XFontStyle.Regular);
                fHead = new XFont("Arial", 11, XFontStyle.Bold);
                fBody = new XFont("Arial", 9.5, XFontStyle.Regular);
                fBold = new XFont("Arial", 9.5, XFontStyle.Bold);
                fSmall = new XFont("Arial", 8, XFontStyle.Regular);
                fBig = new XFont("Arial", 18, XFontStyle.Bold);
                fBrand = new XFont("Arial", 20, XFontStyle.Bold);

                doc = new PdfDocument();
                doc.Info.Title = "BookRow - " + data.Title;
                doc.Info.Creator = "BookRow";

                var bmp = LoadLogo();
                if (bmp != null)
                {
                    using (bmp)
                    {
                        logoAspect = (double)bmp.Width / bmp.Height;
                        logo = ToXImage(bmp);
                    }
                }

                NewPage();
                DrawHighlights();
                foreach (var s in data.Sections) DrawSection(s);

                FinishPage();
                doc.Save(path);
                doc.Close();
            }

            // The PdfSharp build in this project has no XImage.FromGdiPlusImage, so the bitmap
            // is encoded to a PNG in memory first and handed to PdfSharp as a stream instead.
            private static XImage ToXImage(Bitmap bmp)
            {
                var ms = new MemoryStream();
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                ms.Position = 0;
                return XImage.FromStream(ms);   // PdfSharp keeps the stream open for the image's lifetime
            }

            // Uses logo.png next to the .exe if present, otherwise draws the BrandMark control to an image.
            private static Bitmap LoadLogo()
            {
                try
                {
                    string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "bookrow_logo.png");
                    if (File.Exists(p))
                        using (var tmp = Image.FromFile(p)) return new Bitmap(tmp);
                }
                catch { }
                try
                {
                    using (var bm = new BrandMark())
                    {
                        var sz = bm.GetPreferredSize(System.Drawing.Size.Empty);
                        if (sz.Width < 20 || sz.Height < 20) sz = new System.Drawing.Size(200, 48);
                        bm.Size = sz;
                        bm.BackColor = System.Drawing.Color.White;
                        var bmp = new Bitmap(sz.Width, sz.Height);
                        bm.DrawToBitmap(bmp, new System.Drawing.Rectangle(System.Drawing.Point.Empty, sz));
                        return bmp;
                    }
                }
                catch { }
                return null;
            }

            // ----- page furniture -----
            private void NewPage()
            {
                if (gfx != null) FinishPage();
                page = doc.AddPage();
                page.Size = PageSize.A4;
                gfx = XGraphics.FromPdfPage(page);
                pageNo++;

                if (logo != null)
                {
                    double h = 34;
                    gfx.DrawImage(logo, M, 34, h * logoAspect, h);
                }
                else
                {
                    gfx.DrawString("BookRow", fBrand, new XSolidBrush(Accent), new XRect(M, 36, 200, 26), XStringFormats.TopLeft);
                }
                gfx.DrawString(data.Title, fTitle, new XSolidBrush(Ink), new XRect(M, 36, CW, 22), XStringFormats.TopRight);
                gfx.DrawString(data.Period, fSub, new XSolidBrush(Muted), new XRect(M, 58, CW, 14), XStringFormats.TopRight);
                gfx.DrawLine(new XPen(Accent, 2), M, 84, M + CW, 84);
                y = 102;
            }

            private void FinishPage()
            {
                gfx.DrawLine(new XPen(Rule, 0.75), M, PageH - 44, M + CW, PageH - 44);
                gfx.DrawString("BookRow  |  Generated " + data.Generated, fSmall, new XSolidBrush(Muted),
                    new XRect(M, PageH - 38, CW, 12), XStringFormats.TopLeft);
                gfx.DrawString("Page " + pageNo, fSmall, new XSolidBrush(Muted),
                    new XRect(M, PageH - 38, CW, 12), XStringFormats.TopRight);
                gfx.Dispose();
                gfx = null;
            }

            // ----- content -----
            private void DrawHighlights()
            {
                int n = data.Highlights.Count;
                if (n == 0) return;
                double gap = 10, w = (CW - gap * (n - 1)) / n, h = 56;
                for (int i = 0; i < n; i++)
                {
                    double x = M + i * (w + gap);
                    gfx.DrawRectangle(new XSolidBrush(Band), x, y, w, h);
                    gfx.DrawRectangle(new XSolidBrush(Accent), x, y, 3, h);
                    gfx.DrawString(data.Highlights[i][0], fSmall, new XSolidBrush(Muted), new XRect(x + 12, y + 9, w - 16, 12), XStringFormats.TopLeft);
                    gfx.DrawString(data.Highlights[i][1], fBig, new XSolidBrush(Ink), new XRect(x + 12, y + 24, w - 16, 24), XStringFormats.TopLeft);
                }
                y += h + 22;
            }

            private void DrawSection(ReportSection s)
            {
                if (y + 30 + RowH * 2 > Bottom) NewPage();

                gfx.DrawString(s.Heading, fHead, new XSolidBrush(Accent), new XRect(M, y, CW, 16), XStringFormats.TopLeft);
                gfx.DrawLine(new XPen(Rule, 0.75), M, y + 18, M + CW, y + 18);
                y += 26;

                if (s.Rows.Count == 0)
                {
                    gfx.DrawString(s.Note ?? "Nothing to show.", fBody, new XSolidBrush(Muted), new XRect(M, y, CW, 14), XStringFormats.TopLeft);
                    y += 26;
                    return;
                }

                if (s.Header != null) DrawTableHeader(s);

                for (int i = 0; i < s.Rows.Count; i++)
                {
                    if (y + RowH > Bottom)
                    {
                        NewPage();
                        if (s.Header != null) DrawTableHeader(s);
                    }
                    DrawRow(s, s.Rows[i], s.BoldRows.Contains(i) ? fBold : fBody);
                    gfx.DrawLine(new XPen(Rule, 0.5), M, y + RowH, M + CW, y + RowH);
                    y += RowH;
                }
                y += 18;
            }

            private void DrawTableHeader(ReportSection s)
            {
                gfx.DrawRectangle(new XSolidBrush(Band), M, y, CW, RowH);
                DrawRow(s, s.Header, fBold);
                y += RowH;
            }

            private void DrawRow(ReportSection s, string[] cells, XFont font)
            {
                double x = M;
                for (int c = 0; c < cells.Length && c < s.Widths.Length; c++)
                {
                    double w = CW * s.Widths[c];
                    var fmt = (c < s.Align.Length && s.Align[c] == 'R') ? XStringFormats.TopRight : XStringFormats.TopLeft;
                    gfx.DrawString(cells[c] ?? "", font, new XSolidBrush(Ink), new XRect(x + 6, y + 5, w - 12, RowH - 5), fmt);
                    x += w;
                }
            }
        }
    }
}