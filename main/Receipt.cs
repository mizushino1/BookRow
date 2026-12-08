using Npgsql;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace main
{
    // Everything printed on a receipt.
    public class ReceiptData
    {
        public bool IsReturn;
        public int LoanId;
        public string ClientCode, ClientName, BookTitle, Barcode, ServedBy;
        public DateTime Borrowed, Due;
        public DateTime? Returned;
        public decimal Fine;
        public int DaysLate;

        // Filled in once the fine has been paid.
        public bool Paid;
        public decimal BorrowFee;
        public string DiscountType, PaymentMethod, PaymentReference, CardBrand;
        public decimal FineBase, DiscountRate, DiscountAmount, VatRate, VatAmount, TotalPaid, Tendered, ChangeGiven;   // rates are percents

        public string ReceiptNo { get { return "L" + LoanId.ToString("D6"); } }
    }

    // Looks up the loan behind a barcode (the most recent loan of that copy) for a checkout or return receipt.
    public class ReceiptService
    {
        public ReceiptData Build(string barcode, int accountId, bool isReturn, decimal fine, int loanId = 0)
        {
            string sql = @"
SELECT l.loan_id, l.client_code, cl.first_name, cl.last_name, b.title, c.barcode,
       l.date_borrowed, l.due_date, l.date_returned
FROM loans l
JOIN copies c  ON c.copy_id = l.copy_id
JOIN books b   ON b.book_code = c.book_code
JOIN clients cl ON cl.client_code = l.client_code
WHERE " + (loanId > 0 ? "l.loan_id = @id" : "c.barcode = @b") + @"
ORDER BY l.loan_id DESC
LIMIT 1";

            using (var conn = Db.Open())
            {
                ReceiptData d;
                using (var cmd = new NpgsqlCommand(sql, conn))
                {
                    if (loanId > 0) cmd.Parameters.AddWithValue("id", loanId);
                    else cmd.Parameters.AddWithValue("b", barcode);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (!r.Read()) return null;
                        d = new ReceiptData
                        {
                            IsReturn = isReturn,
                            LoanId = r.GetInt32(0),
                            ClientCode = r.GetString(1),
                            ClientName = r.GetString(2) + " " + r.GetString(3),
                            BookTitle = r.GetString(4),
                            Barcode = r.GetString(5),
                            Borrowed = r.GetDateTime(6),
                            Due = r.GetDateTime(7),
                            Returned = r.IsDBNull(8) ? (DateTime?)null : r.GetDateTime(8),
                            Fine = fine
                        };
                    }
                }

                if (d.Returned.HasValue)
                {
                    int late = (d.Returned.Value.Date - d.Due.Date).Days;
                    d.DaysLate = late > 0 ? late : 0;
                }

                if (isReturn)
                {
                    using (var cmd = new NpgsqlCommand(
                        @"SELECT fine_amount, discount_type, discount_rate, discount_amount, vat_rate, vat_amount,
                                 total_paid, amount_tendered, change_given, payment_method, borrow_fee, payment_reference, card_brand
                          FROM payments WHERE loan_id = @l AND status = 'paid' ORDER BY payment_id DESC LIMIT 1", conn))
                    {
                        cmd.Parameters.AddWithValue("l", d.LoanId);
                        using (var pr = cmd.ExecuteReader())
                        {
                            if (pr.Read())
                            {
                                d.Paid = true;
                                d.FineBase = pr.IsDBNull(0) ? 0m : pr.GetDecimal(0);
                                d.DiscountType = pr.IsDBNull(1) ? null : pr.GetString(1);
                                d.DiscountRate = pr.GetDecimal(2);
                                d.DiscountAmount = pr.GetDecimal(3);
                                d.VatRate = pr.GetDecimal(4);
                                d.VatAmount = pr.GetDecimal(5);
                                d.TotalPaid = pr.IsDBNull(6) ? 0m : pr.GetDecimal(6);
                                d.Tendered = pr.IsDBNull(7) ? 0m : pr.GetDecimal(7);
                                d.ChangeGiven = pr.IsDBNull(8) ? 0m : pr.GetDecimal(8);
                                d.PaymentMethod = pr.IsDBNull(9) ? null : pr.GetString(9);
                                d.BorrowFee = pr.IsDBNull(10) ? 0m : pr.GetDecimal(10);
                                d.PaymentReference = pr.IsDBNull(11) ? null : pr.GetString(11);
                                d.CardBrand = pr.IsDBNull(12) ? null : pr.GetString(12);
                            }
                        }
                    }
                }

                using (var cmd = new NpgsqlCommand("SELECT username FROM accounts WHERE account_id = @id", conn))
                {
                    cmd.Parameters.AddWithValue("id", accountId);
                    var u = cmd.ExecuteScalar();
                    d.ServedBy = u == null ? "" : u.ToString();
                }
                return d;
            }
        }
    }

    // Draws the receipt as a bitmap so the same picture is used on screen and on paper.
    public static class ReceiptRenderer
    {
        public static Bitmap Render(ReceiptData d, float s)
        {
            int w = (int)(320 * s);
            int pad = (int)(18 * s);
            int used;
            using (var tall = new Bitmap(w, (int)(1400 * s)))
            {
                using (var g = Graphics.FromImage(tall)) used = Draw(g, d, w, pad, s);
                int h = Math.Min(used + pad, tall.Height);
                var result = new Bitmap(w, h);
                using (var g = Graphics.FromImage(result))
                {
                    g.Clear(Color.White);
                    g.DrawImage(tall, new Rectangle(0, 0, w, h), new Rectangle(0, 0, w, h), GraphicsUnit.Pixel);
                }
                return result;
            }
        }

        private static int Draw(Graphics g, ReceiptData d, int w, int pad, float s)
        {
            g.Clear(Color.White);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            int cw = w - 2 * pad;
            int y = pad;

            using (var fTitle = new Font("Segoe UI", 15f * s, FontStyle.Bold))
            using (var fKind = new Font("Segoe UI", 9.5f * s, FontStyle.Bold))
            using (var fLabel = new Font("Segoe UI", 8.5f * s))
            using (var fValue = new Font("Segoe UI", 9.5f * s, FontStyle.Bold))
            using (var fSmall = new Font("Segoe UI", 8f * s))
            using (var center = new StringFormat { Alignment = StringAlignment.Center })
            using (var dash = new Pen(Color.Gray, Math.Max(1f, s)) { DashStyle = DashStyle.Dash })
            {
                y = Centered(g, "BookRow Library", fTitle, Brushes.Black, center, pad, cw, y);
                y = Centered(g, d.IsReturn ? "RETURN RECEIPT" : "CHECKOUT RECEIPT", fKind, Brushes.DimGray, center, pad, cw, y + (int)(2 * s));
                y = Line(g, dash, w, pad, y + (int)(8 * s), s);

                y = Row(g, "Receipt no.", d.ReceiptNo, fLabel, fValue, w, pad, y, s);
                y = Row(g, "Date", DateTime.Now.ToString("MMM dd, yyyy  hh:mm tt"), fLabel, fValue, w, pad, y, s);
                y = Line(g, dash, w, pad, y, s);

                y = Row(g, "Borrower", d.ClientName, fLabel, fValue, w, pad, y, s);
                y = Row(g, "Client code", d.ClientCode, fLabel, fValue, w, pad, y, s);
                y = Line(g, dash, w, pad, y, s);

                y = Row(g, "Book", d.BookTitle, fLabel, fValue, w, pad, y, s);
                y = Row(g, "Copy barcode", d.Barcode, fLabel, fValue, w, pad, y, s);
                y = Line(g, dash, w, pad, y, s);

                y = Row(g, "Borrowed", d.Borrowed.ToString("MMM dd, yyyy"), fLabel, fValue, w, pad, y, s);
                y = Row(g, "Due date", d.Due.ToString("MMM dd, yyyy"), fLabel, fValue, w, pad, y, s);
                if (d.IsReturn && d.Returned.HasValue)
                    y = Row(g, "Returned", d.Returned.Value.ToString("MMM dd, yyyy"), fLabel, fValue, w, pad, y, s);
                if (d.IsReturn && d.DaysLate > 0)
                    y = Row(g, "Days late", d.DaysLate.ToString(), fLabel, fValue, w, pad, y, s);
                y = Line(g, dash, w, pad, y, s);

                if (d.IsReturn && d.Paid)
                {
                    // payment breakdown: fee, VAT, fine, discount, total, how it was paid
                    y = Row(g, "Borrowing fee", d.BorrowFee.ToString("N2"), fLabel, fValue, w, pad, y, s);
                    y = Row(g, "VAT " + d.VatRate.ToString("0.##") + "%", d.VatAmount.ToString("N2"), fLabel, fValue, w, pad, y, s);
                    if (d.FineBase > 0)
                        y = Row(g, "Overdue fine", d.FineBase.ToString("N2"), fLabel, fValue, w, pad, y, s);
                    if (d.DiscountAmount > 0)
                    {
                        y = Row(g, "Discount type", d.DiscountType, fLabel, fValue, w, pad, y, s);
                        y = Row(g, "Discount " + d.DiscountRate.ToString("0.##") + "%", "-" + d.DiscountAmount.ToString("N2"), fLabel, fValue, w, pad, y, s);
                    }

                    int tb = (int)(34 * s);
                    y += (int)(4 * s);
                    using (var br = new SolidBrush(Color.FromArgb(220, 252, 231)))
                        g.FillRectangle(br, pad, y, cw, tb);
                    using (var vf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    using (var bf = new Font("Segoe UI", 11f * s, FontStyle.Bold))
                        g.DrawString("TOTAL PAID:  " + d.TotalPaid.ToString("N2"), bf, Brushes.DarkGreen, new RectangleF(pad, y, cw, tb), vf);
                    y += tb + (int)(10 * s);

                    y = Row(g, "Payment", d.PaymentMethod, fLabel, fValue, w, pad, y, s);
                    if (d.PaymentMethod == "GCash" && !string.IsNullOrEmpty(d.PaymentReference))
                        y = Row(g, "GCash no.", PaymentService.MaskGcash(d.PaymentReference), fLabel, fValue, w, pad, y, s);
                    if (d.PaymentMethod == "Card" && !string.IsNullOrEmpty(d.PaymentReference))
                        y = Row(g, "Card", d.CardBrand + "  ****" + d.PaymentReference, fLabel, fValue, w, pad, y, s);
                    if (d.PaymentMethod == "Cash")
                    {
                        y = Row(g, "Cash received", d.Tendered.ToString("N2"), fLabel, fValue, w, pad, y, s);
                        y = Row(g, "Change", d.ChangeGiven.ToString("N2"), fLabel, fValue, w, pad, y, s);
                    }
                    y = Line(g, dash, w, pad, y, s);
                }
                else if (d.IsReturn && d.Fine > 0)
                {
                    int bh = (int)(34 * s);
                    using (var br = new SolidBrush(Color.FromArgb(254, 226, 226)))
                        g.FillRectangle(br, pad, y, cw, bh);
                    using (var vf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    using (var bf = new Font("Segoe UI", 11f * s, FontStyle.Bold))
                        g.DrawString("FINE DUE:  " + d.Fine.ToString("N2"), bf, Brushes.Firebrick, new RectangleF(pad, y, cw, bh), vf);
                    y += bh + (int)(10 * s);
                }

                y = Row(g, "Served by", d.ServedBy, fLabel, fValue, w, pad, y, s);
                y += (int)(8 * s);

                // receipt number as a Code 128 barcode
                using (var bc = BarcodeGenerator.Render(d.ReceiptNo, null, 2, 46))
                {
                    float k = (cw * 0.7f) / bc.Width;
                    int bw = (int)(bc.Width * k), bhh = (int)(bc.Height * k);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bc, pad + (cw - bw) / 2, y, bw, bhh);
                    y += bhh + (int)(8 * s);
                }

                string footer;
                if (!d.IsReturn)
                    footer = "Please return on or before the due date.\nLate fine: " + CirculationController.FinePerDay.ToString("N2") + " per day.";
                else if (d.Paid)
                    footer = "Thank you for your payment.\nPlease keep this receipt.";
                else if (d.Fine > 0)
                    footer = "Please pay the fine at the desk\nbefore borrowing again.";
                else
                    footer = "Thank you for returning on time!";
                y = Centered(g, footer, fSmall, Brushes.DimGray, center, pad, cw, y);
            }
            return y;
        }

        private static int Centered(Graphics g, string text, Font f, Brush b, StringFormat sf, int pad, int cw, int y)
        {
            SizeF sz = g.MeasureString(text, f, cw);
            g.DrawString(text, f, b, new RectangleF(pad, y, cw, sz.Height + 2), sf);
            return y + (int)Math.Ceiling(sz.Height);
        }

        private static int Line(Graphics g, Pen p, int w, int pad, int y, float s)
        {
            int ly = y + (int)(6 * s);
            g.DrawLine(p, pad, ly, w - pad, ly);
            return ly + (int)(8 * s);
        }

        private static int Row(Graphics g, string label, string value, Font lf, Font vf, int w, int pad, int y, float s)
        {
            int contentW = w - 2 * pad;
            int valueW = (int)(contentW * 0.62f);
            int labelW = contentW - valueW;
            value = value ?? "";
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
            {
                SizeF vs = g.MeasureString(value, vf, valueW);
                g.DrawString(label, lf, Brushes.DimGray, new RectangleF(pad, y + 2 * s, labelW, 20 * s));
                g.DrawString(value, vf, Brushes.Black, new RectangleF(pad + labelW, y, valueW, vs.Height + 2), right);
                return y + (int)Math.Ceiling(Math.Max(vs.Height, 20 * s)) + (int)(4 * s);
            }
        }
    }

    // Shows a receipt and lets the librarian print it.
    public class ReceiptForm : Form
    {
        private readonly ReceiptData _d;

        public ReceiptForm(ReceiptData d)
        {
            _d = d;
            Text = d.IsReturn ? "Return receipt" : "Checkout receipt";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(420, 680);
            BackColor = Theme.Bg;
            Font = Theme.Base;

            var paper = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg };
            var pic = new PictureBox
            {
                SizeMode = PictureBoxSizeMode.AutoSize,
                Image = ReceiptRenderer.Render(d, 1f),
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(48, 16)
            };
            paper.Controls.Add(pic);

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 66, Padding = new Padding(16, 12, 16, 8), BackColor = Theme.Bg };
            var btnPrint = new RButton("Print receipt", BtnKind.Primary) { MinimumSize = new Size(150, 42), Margin = new Padding(0, 0, 10, 0) };
            btnPrint.Click += BtnPrint_Click;
            var btnClose = new Button { Text = "Close", Size = new Size(90, 42), DialogResult = DialogResult.Cancel };
            top.Controls.Add(btnPrint);
            top.Controls.Add(btnClose);

            Controls.Add(paper);   // fill first, then the top bar
            Controls.Add(top);
            AcceptButton = btnClose;
            CancelButton = btnClose;

            FormClosed += delegate { if (pic.Image != null) pic.Image.Dispose(); };
        }

        private void BtnPrint_Click(object sender, EventArgs e)
        {
            using (var doc = new PrintDocument())
            {
                doc.DocumentName = "BookRow receipt";
                doc.PrintPage += Doc_PrintPage;
                using (var dlg = new PrintPreviewDialog { Document = doc, Width = 900, Height = 700 })
                    dlg.ShowDialog(this);
            }
        }

        // Print units are 1/100 inch: the receipt is printed 3 inches wide.
        private void Doc_PrintPage(object sender, PrintPageEventArgs e)
        {
            using (var bmp = ReceiptRenderer.Render(_d, 2f))
            {
                float k = 300f / bmp.Width;
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(bmp, e.MarginBounds.Left, e.MarginBounds.Top, bmp.Width * k, bmp.Height * k);
            }
            e.HasMorePages = false;
        }
    }
}