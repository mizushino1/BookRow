using Npgsql;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace main
{
    // ------------------------------------------------------------------ pricing
    // Registration and renewal are charged a flat fee that already includes VAT
    // and is never discounted (unlike the borrowing fee / overdue fine flow in Payment.cs).
    public static class ClientFees
    {
        public const decimal RegistrationFee = 50m;
        public const decimal RenewalFee = 50m;

        public static decimal For(string paymentType)
        {
            return paymentType == "renewal" ? RenewalFee : RegistrationFee;
        }

        public static string Label(string paymentType)
        {
            return paymentType == "renewal" ? "Renewal" : "Registration";
        }
    }

    // ------------------------------------------------------------------ data + db
    public class FeePaymentResult
    {
        public int PaymentId;
        public string ClientCode, ClientName, PaymentType, ServedBy, PaymentMethod, PaymentReference, CardBrand;
        public PaymentBreakdown Breakdown;
        public decimal Tendered, ChangeGiven;
        public DateTime PaidOn;
        public string ReceiptNo { get { return (PaymentType == "renewal" ? "R" : "N") + PaymentId.ToString("D6"); } }
    }

    // Charges a flat, VAT-inclusive fee (registration or renewal) and records it in the payments table.
    public class ClientFeeService
    {
        public FeePaymentResult Charge(string clientCode, string clientName, string paymentType, int accountId, string method, decimal tendered, string reference, string cardBrand)
        {
            if (Array.IndexOf(PaymentService.Methods, method) < 0) throw new InvalidOperationException("Choose a payment method.");
            PaymentService.CheckDetails(method, reference, cardBrand);
            string refValue = (method == "GCash" || method == "Card") ? reference : null;
            string brandValue = method == "Card" ? cardBrand : null;
            decimal fee = ClientFees.For(paymentType);
            var b = PaymentCalc.ComputeInclusive(fee);
            decimal received = method == "Cash" ? tendered : b.Total;
            if (received < b.Total) throw new InvalidOperationException("The amount received is less than the total due (" + b.Total.ToString("N2") + ").");

            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(
                @"INSERT INTO payments (loan_id, client_code, payment_type, account_id, payment_amount, status,
                                         date_created, date_paid, fine_amount, borrow_fee, discount_type, discount_rate,
                                         discount_amount, vat_rate, vat_amount, total_paid, amount_tendered, change_given, payment_method,
                                         payment_reference, card_brand)
                  VALUES (NULL, @cc, @pt, @acc, @tot, 'paid',
                          CURRENT_DATE, CURRENT_DATE, 0, @fee, NULL, 0,
                          0, @vr, @va, @tot, @ten, @chg, @pm,
                          @pref, @cb)
                  RETURNING payment_id", conn))
            {
                cmd.Parameters.AddWithValue("cc", clientCode);
                cmd.Parameters.AddWithValue("pt", paymentType);
                cmd.Parameters.AddWithValue("acc", accountId);
                cmd.Parameters.AddWithValue("tot", b.Total);
                cmd.Parameters.AddWithValue("fee", b.Net);
                cmd.Parameters.AddWithValue("vr", b.VatRate * 100m);
                cmd.Parameters.AddWithValue("va", b.Vat);
                cmd.Parameters.AddWithValue("ten", received);
                cmd.Parameters.AddWithValue("chg", received - b.Total);
                cmd.Parameters.AddWithValue("pm", method);
                cmd.Parameters.AddWithValue("pref", refValue == null ? (object)DBNull.Value : refValue);
                cmd.Parameters.AddWithValue("cb", brandValue == null ? (object)DBNull.Value : brandValue);
                int id = Convert.ToInt32(cmd.ExecuteScalar());

                string servedBy = "";
                using (var cmd2 = new NpgsqlCommand("SELECT username FROM accounts WHERE account_id = @id", conn))
                {
                    cmd2.Parameters.AddWithValue("id", accountId);
                    var u = cmd2.ExecuteScalar();
                    servedBy = u == null ? "" : u.ToString();
                }

                return new FeePaymentResult
                {
                    PaymentId = id,
                    ClientCode = clientCode,
                    ClientName = clientName,
                    PaymentType = paymentType,
                    ServedBy = servedBy,
                    PaymentMethod = method,
                    PaymentReference = refValue,
                    CardBrand = brandValue,
                    Breakdown = b,
                    Tendered = received,
                    ChangeGiven = received - b.Total,
                    PaidOn = DateTime.Now
                };
            }
        }
    }

    // ------------------------------------------------------------------ collect-payment dialog
    public class FeePaymentForm : ModalForm
    {
        private readonly string _clientCode, _clientName, _paymentType;
        private readonly int _accountId;
        private readonly ClientFeeService _svc = new ClientFeeService();
        private SelectBox cboMethod;
        private InputBox txtTendered;
        private readonly PaymentDetails _details = new PaymentDetails();
        private Label capTendered, nChange;
        private Label vFee, vVat, vTotal, vChange;
        private AlertLabel lblError;
        private PaymentBreakdown _b;

        public FeePaymentResult Result { get; private set; }

        public FeePaymentForm(string clientCode, string clientName, string paymentType, int accountId)
            : base("Collect " + ClientFees.Label(paymentType).ToLowerInvariant() + " fee", 440, 720)
        {
            _clientCode = clientCode;
            _clientName = clientName;
            _paymentType = paymentType;
            _accountId = accountId;

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 10 + PaymentDetails.RowsNeeded, Padding = new Padding(32, 26, 32, 22) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 10 + PaymentDetails.RowsNeeded; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var detail = new Label
            {
                Text = clientName + "  (" + clientCode + ")",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = true,
                MaximumSize = new Size(370, 0),
                Margin = new Padding(2, 0, 0, 10)
            };

            cboMethod = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Placeholder = "Select method" };
            cboMethod.Items.AddRange(PaymentService.Methods);
            cboMethod.SelectedIndex = 0;
            txtTendered = Field("Amount received");
            txtTendered.NumbersOnly = true; txtTendered.AllowDecimal = true; txtTendered.MaxLength = 9;
            capTendered = Theme.Caption("Cash received");

            var g = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 14, 0, 0) };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));
            Label dummy, nVat;
            vFee = SummaryRow(g, 0, ClientFees.Label(paymentType) + " fee (net of VAT)", false, out dummy);
            vVat = SummaryRow(g, 1, "VAT", false, out nVat);
            vTotal = SummaryRow(g, 2, "Total to pay", true, out dummy);
            vChange = SummaryRow(g, 3, "Change", false, out nChange);
            nVat.Text = "VAT (" + (PaymentCalc.VatRate * 100m).ToString("0.##") + "%)";

            lblError = new AlertLabel { MaximumSize = new Size(370, 0) };

            var btnSave = new RButton("Confirm payment", BtnKind.Primary) { MinimumSize = new Size(170, 46), Margin = new Padding(0, 0, 10, 0) };
            btnSave.Click += delegate { Confirm(); };
            var btnCancel = new RButton("Cancel", BtnKind.Secondary) { MinimumSize = new Size(100, 46), Margin = new Padding(0) };
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 18, 0, 0) };
            buttons.Controls.Add(btnSave);
            buttons.Controls.Add(btnCancel);

            cboMethod.SelectedIndexChanged += delegate { Recalc(); FocusPaymentField(); };
            _details.SubmitOnEnter(Confirm);
            txtTendered.TextChanged += delegate { Recalc(); };
            EnterTo(txtTendered, Confirm);

            int r = 0;
            t.Controls.Add(Theme.HeadingLabel(ClientFees.Label(paymentType) + " fee"), 0, r++);
            t.Controls.Add(detail, 0, r++);
            t.Controls.Add(Theme.Caption("Payment method"), 0, r++);
            t.Controls.Add(cboMethod, 0, r++);
            t.Controls.Add(capTendered, 0, r++);
            t.Controls.Add(txtTendered, 0, r++);
            _details.AddTo(t, ref r);
            t.Controls.Add(g, 0, r++);
            t.Controls.Add(lblError, 0, r++);
            t.Controls.Add(buttons, 0, r++);
            Controls.Add(t);

            Recalc();
            Shown += delegate { txtTendered.Focus(); };
        }

        private static InputBox Field(string placeholder)
        {
            var b = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            b.SetPlaceholder(placeholder);
            return b;
        }

        private static void EnterTo(InputBox box, Action action)
        {
            box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { action(); e.SuppressKeyPress = true; } };
        }

        private static Label SummaryRow(TableLayoutPanel g, int row, string caption, bool strong, out Label name)
        {
            name = new Label { Text = caption, Font = strong ? Theme.Semibold : Theme.Base, ForeColor = strong ? Theme.Text : Theme.Muted, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 5, 0, 5) };
            var value = new Label { Text = "", Font = strong ? Theme.Heading : Theme.Semibold, ForeColor = Theme.Text, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0, 3, 0, 3) };
            g.Controls.Add(name, 0, row);
            g.Controls.Add(value, 1, row);
            return value;
        }

        private static string Money(decimal v) { return v.ToString("N2"); }

        private static bool TryMoney(string s, out decimal v)
        {
            return decimal.TryParse((s ?? "").Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) && v >= 0;   // the box only accepts digits and one "."
        }

        private void Recalc()
        {
            if (vTotal == null) return;
            _b = PaymentCalc.ComputeInclusive(ClientFees.For(_paymentType));
            vFee.Text = Money(_b.Net);
            vVat.Text = Money(_b.Vat);
            vTotal.Text = Money(_b.Total);

            bool cash = (cboMethod.SelectedItem as string) == "Cash";
            _details.Show(cboMethod.SelectedItem as string);
            capTendered.Visible = txtTendered.Visible = nChange.Visible = vChange.Visible = cash;
            if (cash)
            {
                decimal got;
                if (TryMoney(txtTendered.Text, out got) && got >= _b.Total) { vChange.Text = Money(got - _b.Total); vChange.ForeColor = Theme.Text; }
                else { vChange.Text = "—"; vChange.ForeColor = Theme.Muted; }
            }
        }

        private void FocusPaymentField()
        {
            string m = cboMethod.SelectedItem as string;
            if (m == "Cash") txtTendered.Focus(); else _details.FocusFor(m);
        }

        private void Confirm()
        {
            lblError.Clear();
            string method = cboMethod.SelectedItem as string;
            decimal received = _b.Total;
            if (method == "Cash")
            {
                if (!TryMoney(txtTendered.Text, out received))
                { lblError.ShowMessage("Enter the cash amount received.", false); return; }
                if (received < _b.Total)
                { lblError.ShowMessage("The cash received is less than the total of " + Money(_b.Total) + ".", false); return; }
            }

            string reference, brand;
            string detailError = _details.Validate(method, out reference, out brand);
            if (detailError != null) { lblError.ShowMessage(detailError, false); return; }

            try
            {
                Result = _svc.Charge(_clientCode, _clientName, _paymentType, _accountId, method, received, reference, brand);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (InvalidOperationException ex) { lblError.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblError.ShowMessage("Could not record the payment: " + ex.Message, false); }
        }
    }

    // ------------------------------------------------------------------ receipt
    public static class FeeReceiptRenderer
    {
        public static Bitmap Render(FeePaymentResult d, float s)
        {
            int w = (int)(320 * s);
            int pad = (int)(18 * s);
            int used;
            using (var tall = new Bitmap(w, (int)(900 * s)))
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

        private static int Draw(Graphics g, FeePaymentResult d, int w, int pad, float s)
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
                y = Centered(g, ClientFees.Label(d.PaymentType).ToUpperInvariant() + " RECEIPT", fKind, Brushes.DimGray, center, pad, cw, y + (int)(2 * s));
                y = Line(g, dash, w, pad, y + (int)(8 * s), s);

                y = Row(g, "Receipt no.", d.ReceiptNo, fLabel, fValue, w, pad, y, s);
                y = Row(g, "Date", d.PaidOn.ToString("MMM dd, yyyy  hh:mm tt"), fLabel, fValue, w, pad, y, s);
                y = Line(g, dash, w, pad, y, s);

                y = Row(g, "Client", d.ClientName, fLabel, fValue, w, pad, y, s);
                y = Row(g, "Client code", d.ClientCode, fLabel, fValue, w, pad, y, s);
                y = Line(g, dash, w, pad, y, s);

                y = Row(g, ClientFees.Label(d.PaymentType) + " fee", d.Breakdown.Net.ToString("N2"), fLabel, fValue, w, pad, y, s);
                y = Row(g, "VAT " + (d.Breakdown.VatRate * 100m).ToString("0.##") + "% (included)", d.Breakdown.Vat.ToString("N2"), fLabel, fValue, w, pad, y, s);

                int tb = (int)(34 * s);
                y += (int)(4 * s);
                using (var br = new SolidBrush(Color.FromArgb(220, 252, 231)))
                    g.FillRectangle(br, pad, y, cw, tb);
                using (var vf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var bf = new Font("Segoe UI", 11f * s, FontStyle.Bold))
                    g.DrawString("TOTAL PAID:  " + d.Breakdown.Total.ToString("N2"), bf, Brushes.DarkGreen, new RectangleF(pad, y, cw, tb), vf);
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

                y = Row(g, "Served by", d.ServedBy, fLabel, fValue, w, pad, y, s);
                y += (int)(8 * s);

                using (var bc = BarcodeGenerator.Render(d.ReceiptNo, null, 2, 46))
                {
                    float k = (cw * 0.7f) / bc.Width;
                    int bw = (int)(bc.Width * k), bhh = (int)(bc.Height * k);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bc, pad + (cw - bw) / 2, y, bw, bhh);
                    y += bhh + (int)(8 * s);
                }

                y = Centered(g, "Thank you for your payment.\nPlease keep this receipt.", fSmall, Brushes.DimGray, center, pad, cw, y);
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

    public class FeeReceiptForm : Form
    {
        public FeeReceiptForm(FeePaymentResult d)
        {
            Text = ClientFees.Label(d.PaymentType) + " receipt";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(420, 560);
            BackColor = Theme.Bg;
            Font = Theme.Base;

            var paper = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg };
            var pic = new PictureBox
            {
                SizeMode = PictureBoxSizeMode.AutoSize,
                Image = FeeReceiptRenderer.Render(d, 1f),
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(48, 16)
            };
            paper.Controls.Add(pic);

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 66, Padding = new Padding(16, 12, 16, 8), BackColor = Theme.Bg };
            var btnPrint = new RButton("Print receipt", BtnKind.Primary) { MinimumSize = new Size(150, 42), Margin = new Padding(0, 0, 10, 0) };
            btnPrint.Click += delegate
            {
                using (var doc = new PrintDocument())
                {
                    doc.DocumentName = "BookRow receipt";
                    doc.PrintPage += (s, e) =>
                    {
                        using (var bmp = FeeReceiptRenderer.Render(d, 2f))
                        {
                            float k = 300f / bmp.Width;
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