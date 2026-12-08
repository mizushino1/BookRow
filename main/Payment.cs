using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using Npgsql;

namespace main
{
    // ------------------------------------------------------------------ pricing rules
    public class DiscountOption
    {
        public string Name;
        public decimal Rate;   // 0.20 = 20%
        public override string ToString() { return Rate > 0 ? Name + " (" + (Rate * 100m).ToString("0.##") + "%)" : Name; }
    }

    // What the borrower pays: borrowing fee + 12% VAT on it, plus the overdue fine (no VAT), then the discount off that whole total.
    public class PaymentBreakdown
    {
        public decimal BorrowFee, Fine, Subtotal, Gross, DiscountRate, Discount, Net, VatRate, Vat, Total;
    }

    public static class PaymentCalc
    {
        public const decimal BorrowFee = 89.29m;           // standard fee for every book borrowed, before VAT (89.29 + 12% VAT = 100.00). Charged when the book is returned.
        public const decimal VatRate = 0.12m;              // 12% VAT, added on top of the discounted amount
        public const int SeniorAge = 60;

        public static readonly DiscountOption NoDiscount = new DiscountOption { Name = "No discount", Rate = 0m };
        public static readonly DiscountOption Senior = new DiscountOption { Name = "Senior Citizen", Rate = 0.20m };
        public static readonly DiscountOption Pwd = new DiscountOption { Name = "PWD", Rate = 0.20m };
        public static readonly DiscountOption Student = new DiscountOption { Name = "Student", Rate = 0.10m };

        public static bool IsSenior(DateTime? birthdate)
        {
            if (!birthdate.HasValue) return false;
            DateTime today = DateTime.Today, b = birthdate.Value.Date;
            int age = today.Year - b.Year;
            if (b > today.AddYears(-age)) age--;
            return age >= SeniorAge;
        }

        // The discount comes from the client's record: senior by birthdate, otherwise their client type.
        public static DiscountOption DiscountFor(DateTime? birthdate, string clientType)
        {
            if (IsSenior(birthdate)) return Senior;
            if (clientType == "pwd") return Pwd;
            if (clientType == "student") return Student;
            return NoDiscount;
        }

        public static decimal Round2(decimal v) { return Math.Round(v, 2, MidpointRounding.AwayFromZero); }

        public static PaymentBreakdown Compute(decimal borrowFee, decimal fine, decimal discountRate)
        {
            var b = new PaymentBreakdown { BorrowFee = Round2(borrowFee), Fine = Round2(fine), DiscountRate = discountRate, VatRate = VatRate };
            b.Subtotal = b.BorrowFee + b.Fine;                 // borrowing fee + overdue fine, before VAT
            b.Net = b.BorrowFee;                               // the amount VAT is charged on
            b.Vat = Round2(b.BorrowFee * VatRate);             // VAT on the borrowing fee only (the fine has no VAT)
            b.Gross = b.BorrowFee + b.Vat + b.Fine;            // fee + VAT + overdue fine
            b.Discount = Round2(b.Gross * discountRate);       // discount comes off that whole total
            b.Total = b.Gross - b.Discount;
            return b;
        }

        // For a flat fee that already includes VAT and is never discounted
        // (client registration and subscription renewal). Backs the VAT out of the total.
        public static PaymentBreakdown ComputeInclusive(decimal totalInclusiveVat)
        {
            var b = new PaymentBreakdown { VatRate = VatRate };
            b.Total = Round2(totalInclusiveVat);
            b.Net = Round2(b.Total / (1 + VatRate));
            b.Vat = b.Total - b.Net;
            b.BorrowFee = b.Net;
            b.Subtotal = b.Total;
            return b;
        }
    }

    // ------------------------------------------------------------------ data
    // A payment that is still waiting to be collected, with everything the payment screen shows.
    public class PendingPayment
    {
        public int PaymentId, LoanId, DaysLate;
        public string ClientCode, ClientName, BookTitle, Barcode;
        public DateTime Due, Returned;
        public decimal BorrowFee, Fine;          // Fine = overdue fine only
        public DiscountOption Discount;
    }

    public class PaymentService
    {
        public static readonly string[] Methods = { "Cash", "GCash", "Card" };
        public static readonly string[] CardBrands = { "Visa", "Mastercard" };

        public static bool IsDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char ch in s) if (ch < '0' || ch > '9') return false;
            return true;
        }

        // reference = the GCash number, or the last 4 digits of the card.
        public static void CheckDetails(string method, string reference, string cardBrand)
        {
            if (method == "GCash")
            {
                if (!IsDigits(reference) || reference.Length != 11 || !reference.StartsWith("09"))
                    throw new InvalidOperationException("Enter the borrower's 11-digit GCash number (09XXXXXXXXX).");
            }
            else if (method == "Card")
            {
                if (Array.IndexOf(CardBrands, cardBrand) < 0) throw new InvalidOperationException("Choose the card type (Visa or Mastercard).");
                if (!IsDigits(reference) || reference.Length != 4) throw new InvalidOperationException("The last 4 digits of the card are missing.");
            }
        }

        // Receipts show only the last 4 digits of a GCash number.
        public static string MaskGcash(string number)
        {
            if (string.IsNullOrEmpty(number) || number.Length < 5) return number ?? "";
            return new string('*', number.Length - 4) + number.Substring(number.Length - 4);
        }

        private const string PendingSql = @"
SELECT p.payment_id, p.loan_id, l.client_code, cl.first_name, cl.last_name, b.title, c.barcode,
       l.due_date, COALESCE(l.date_returned, CURRENT_DATE), COALESCE(p.fine_amount, p.payment_amount),
       p.borrow_fee, cl.birthdate, cl.client_type
FROM payments p
JOIN loans l    ON l.loan_id = p.loan_id
JOIN copies c   ON c.copy_id = l.copy_id
JOIN books b    ON b.book_code = c.book_code
JOIN clients cl ON cl.client_code = l.client_code
WHERE p.status = 'pending' AND ";

        public PendingPayment GetPending(int paymentId) { return Load("p.payment_id = @v", paymentId); }

        public PendingPayment GetOldestPending(string clientCode) { return Load("l.client_code = @v", clientCode); }

        private static PendingPayment Load(string where, object value)
        {
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(PendingSql + where + " ORDER BY p.payment_id LIMIT 1", conn))
            {
                cmd.Parameters.AddWithValue("v", value);
                using (var r = cmd.ExecuteReader())
                {
                    if (!r.Read()) return null;
                    var p = new PendingPayment
                    {
                        PaymentId = r.GetInt32(0),
                        LoanId = r.GetInt32(1),
                        ClientCode = r.GetString(2),
                        ClientName = r.GetString(3) + " " + r.GetString(4),
                        BookTitle = r.GetString(5),
                        Barcode = r.GetString(6),
                        Due = r.GetDateTime(7),
                        Returned = r.GetDateTime(8),
                        Fine = r.GetDecimal(9),
                        BorrowFee = r.GetDecimal(10),
                        Discount = PaymentCalc.DiscountFor(
                            r.IsDBNull(11) ? (DateTime?)null : r.GetDateTime(11),
                            r.IsDBNull(12) ? null : r.GetString(12))
                    };
                    int late = (p.Returned.Date - p.Due.Date).Days;
                    p.DaysLate = late > 0 ? late : 0;
                    return p;
                }
            }
        }

        // How many unpaid payments a borrower has, and their total (before discount and VAT).
        public void PendingFor(string clientCode, out int count, out decimal total)
        {
            using (var conn = Db.Open())
            using (var cmd = new NpgsqlCommand(
                @"SELECT COUNT(*), COALESCE(SUM(p.payment_amount), 0)
                  FROM payments p JOIN loans l ON l.loan_id = p.loan_id
                  WHERE l.client_code = @c AND p.status = 'pending'", conn))
            {
                cmd.Parameters.AddWithValue("c", clientCode);
                using (var r = cmd.ExecuteReader())
                {
                    r.Read();
                    count = Convert.ToInt32(r.GetInt64(0));
                    total = r.GetDecimal(1);
                }
            }
        }

        // Marks the payment as paid and stores the full breakdown. The discount and every amount are worked out here
        // from the stored fee, fine and the client's record, so the database never depends on what the screen showed.
        public PaymentBreakdown Pay(int paymentId, int accountId, string method, decimal tendered, string reference, string cardBrand)
        {
            if (Array.IndexOf(Methods, method) < 0) throw new InvalidOperationException("Choose a payment method.");
            CheckDetails(method, reference, cardBrand);
            string refValue = (method == "GCash" || method == "Card") ? reference : null;
            string brandValue = method == "Card" ? cardBrand : null;

            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                decimal fine, fee; string status; DateTime? birthdate; string clientType;
                using (var cmd = new NpgsqlCommand(
                    @"SELECT COALESCE(p.fine_amount, p.payment_amount), p.borrow_fee, p.status, cl.birthdate, cl.client_type
                      FROM payments p
                      JOIN loans l    ON l.loan_id = p.loan_id
                      JOIN clients cl ON cl.client_code = l.client_code
                      WHERE p.payment_id = @id FOR UPDATE OF p", conn, tx))
                {
                    cmd.Parameters.AddWithValue("id", paymentId);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (!r.Read()) throw new InvalidOperationException("That payment no longer exists.");
                        fine = r.GetDecimal(0);
                        fee = r.GetDecimal(1);
                        status = r.GetString(2);
                        birthdate = r.IsDBNull(3) ? (DateTime?)null : r.GetDateTime(3);
                        clientType = r.IsDBNull(4) ? null : r.GetString(4);
                    }
                }
                if (status != "pending") throw new InvalidOperationException("This payment has already been collected.");

                var discount = PaymentCalc.DiscountFor(birthdate, clientType);
                var b = PaymentCalc.Compute(fee, fine, discount.Rate);
                decimal received = method == "Cash" ? tendered : b.Total;
                if (received < b.Total) throw new InvalidOperationException("The amount received is less than the total due (" + b.Total.ToString("N2") + ").");

                using (var cmd = new NpgsqlCommand(
                    @"UPDATE payments
                      SET status = 'paid', date_paid = CURRENT_DATE, account_id = @acc,
                          borrow_fee = @fee, fine_amount = @fine, discount_type = @dt, discount_rate = @dr, discount_amount = @da,
                          vat_rate = @vr, vat_amount = @va, total_paid = @tot, payment_amount = @tot,
                          amount_tendered = @ten, change_given = @chg, payment_method = @pm,
                          payment_reference = @pref, card_brand = @cb
                      WHERE payment_id = @id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("acc", accountId);
                    cmd.Parameters.AddWithValue("fee", b.BorrowFee);
                    cmd.Parameters.AddWithValue("fine", b.Fine);
                    cmd.Parameters.AddWithValue("dt", discount.Rate > 0 ? (object)discount.Name : DBNull.Value);
                    cmd.Parameters.AddWithValue("dr", discount.Rate * 100m);
                    cmd.Parameters.AddWithValue("da", b.Discount);
                    cmd.Parameters.AddWithValue("vr", b.VatRate * 100m);
                    cmd.Parameters.AddWithValue("va", b.Vat);
                    cmd.Parameters.AddWithValue("tot", b.Total);
                    cmd.Parameters.AddWithValue("ten", received);
                    cmd.Parameters.AddWithValue("chg", received - b.Total);
                    cmd.Parameters.AddWithValue("pm", method);
                    cmd.Parameters.AddWithValue("pref", refValue == null ? (object)DBNull.Value : refValue);
                    cmd.Parameters.AddWithValue("cb", brandValue == null ? (object)DBNull.Value : brandValue);
                    cmd.Parameters.AddWithValue("id", paymentId);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
                return b;
            }
        }
    }

    // ------------------------------------------------------------------ GCash / card inputs
    // The extra inputs for GCash and card payments, shared by every "collect payment" screen.
    // Numbers only. Only the last 4 digits of a card are ever kept; the full card number is not stored.
    public class PaymentDetails
    {
        public const int RowsNeeded = 7;

        private readonly Label capGcash, capBrand, capCard, cardNote;
        private readonly InputBox txtGcash, txtCard;
        private readonly SelectBox cboBrand;

        public PaymentDetails()
        {
            capGcash = Theme.Caption("GCash number");
            txtGcash = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, NumbersOnly = true, MaxLength = 11 };
            txtGcash.SetPlaceholder("09XXXXXXXXX");

            capBrand = Theme.Caption("Card type");
            cboBrand = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Placeholder = "Select Visa or Mastercard" };
            cboBrand.Items.AddRange(PaymentService.CardBrands);

            capCard = Theme.Caption("Card number");
            txtCard = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, NumbersOnly = true, MaxLength = 19 };
            txtCard.SetPlaceholder("Card number (numbers only)");
            cardNote = new Label { Text = "Only the last 4 digits are saved.", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(2, 2, 0, 4) };

            Show(null);
        }

        // Adds the inputs (RowsNeeded rows) to a one-column table.
        public void AddTo(TableLayoutPanel t, ref int row)
        {
            t.Controls.Add(capGcash, 0, row++);
            t.Controls.Add(txtGcash, 0, row++);
            t.Controls.Add(capBrand, 0, row++);
            t.Controls.Add(cboBrand, 0, row++);
            t.Controls.Add(capCard, 0, row++);
            t.Controls.Add(txtCard, 0, row++);
            t.Controls.Add(cardNote, 0, row++);
        }

        public void Show(string method)
        {
            bool gcash = method == "GCash", card = method == "Card";
            capGcash.Visible = txtGcash.Visible = gcash;
            capBrand.Visible = cboBrand.Visible = capCard.Visible = txtCard.Visible = cardNote.Visible = card;
        }

        public void FocusFor(string method)
        {
            if (method == "GCash") txtGcash.Focus();
            else if (method == "Card") txtCard.Focus();
        }

        public void SubmitOnEnter(Action submit)
        {
            KeyEventHandler h = (s, e) => { if (e.KeyCode == Keys.Enter) { submit(); e.SuppressKeyPress = true; } };
            txtGcash.KeyDown += h;
            txtCard.KeyDown += h;
        }

        // Returns an error message, or null when the details are fine.
        // reference = the GCash number, or the last 4 digits of the card.
        public string Validate(string method, out string reference, out string brand)
        {
            reference = null; brand = null;
            if (method == "GCash")
            {
                string g = txtGcash.Text.Trim();
                if (!PaymentService.IsDigits(g) || g.Length != 11 || !g.StartsWith("09"))
                    return "Enter the borrower's 11-digit GCash number (09XXXXXXXXX).";
                reference = g;
            }
            else if (method == "Card")
            {
                brand = cboBrand.SelectedItem as string;
                if (brand == null) return "Choose the card type (Visa or Mastercard).";
                string n = txtCard.Text.Trim();
                if (!PaymentService.IsDigits(n) || n.Length < 13 || n.Length > 19)
                    return "Enter the card number (13 to 19 digits).";
                reference = n.Substring(n.Length - 4);
            }
            return null;
        }
    }

    // ------------------------------------------------------------------ screen
    // The librarian collects the payment here; the receipt is shown only after OK.
    public class PaymentForm : ModalForm
    {
        private readonly PendingPayment _p;
        private readonly int _accountId;
        private readonly PaymentService _svc = new PaymentService();
        private SelectBox cboMethod;
        private InputBox txtTendered;
        private readonly PaymentDetails _details = new PaymentDetails();
        private Label capTendered, nFine, nDiscount, nVat, nChange;
        private Label vFee, vFine, vDiscount, vVat, vTotal, vChange;
        private AlertLabel lblError;
        private PaymentBreakdown _b;

        // The amounts that were charged (valid when the dialog returns OK).
        public PaymentBreakdown Result { get; private set; }

        public PaymentForm(PendingPayment p, int accountId) : base("Collect payment", 480, 860)
        {
            _p = p;
            _accountId = accountId;

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 12 + PaymentDetails.RowsNeeded, Padding = new Padding(32, 26, 32, 22) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 12 + PaymentDetails.RowsNeeded; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            cboMethod = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Placeholder = "Select method" };
            cboMethod.Items.AddRange(PaymentService.Methods);
            cboMethod.SelectedIndex = 0;
            txtTendered = Field("Amount received");
            txtTendered.NumbersOnly = true; txtTendered.AllowDecimal = true; txtTendered.MaxLength = 9;

            var detail = new Label
            {
                Text = p.ClientName + "  (" + p.ClientCode + ")\n" + p.BookTitle + "  ·  " + p.Barcode + "\n" +
                       "Due " + p.Due.ToString("MMM dd, yyyy") + ", returned " + p.Returned.ToString("MMM dd, yyyy") +
                       (p.DaysLate > 0 ? "  ·  " + p.DaysLate + " day(s) late" : "  ·  on time"),
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = true,
                MaximumSize = new Size(400, 0),
                Margin = new Padding(2, 0, 0, 6)
            };
            var discountInfo = new Label
            {
                Text = p.Discount.Rate > 0 ? "Discount: " + p.Discount + ", from the client record." : "No discount on this client's record.",
                Font = Theme.Semibold,
                ForeColor = p.Discount.Rate > 0 ? Theme.Success : Theme.Muted,
                AutoSize = true,
                MaximumSize = new Size(400, 0),
                Margin = new Padding(2, 4, 0, 4)
            };
            capTendered = Theme.Caption("Cash received");

            // totals
            var g = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 14, 0, 0) };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));
            Label dummy;
            vFee = SummaryRow(g, 0, "Borrowing Fee", false, out dummy);
            vVat = SummaryRow(g, 1, "VAT", false, out nVat);
            vFine = SummaryRow(g, 2, "Overdue Fine", false, out nFine);
            vDiscount = SummaryRow(g, 3, "Discount", false, out nDiscount);
            vTotal = SummaryRow(g, 4, "Total Amount", true, out dummy);
            vChange = SummaryRow(g, 5, "Change", false, out nChange);

            lblError = new AlertLabel { MaximumSize = new Size(400, 0) };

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
            t.Controls.Add(Theme.HeadingLabel("Collect payment"), 0, r++);
            t.Controls.Add(Theme.MutedLabel("Collect the payment. The receipt is shown after payment."), 0, r++);
            t.Controls.Add(detail, 0, r++);
            t.Controls.Add(discountInfo, 0, r++);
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

        private static Label SummaryRow(TableLayoutPanel g, int row, string caption, bool strong, out Label name)
        {
            name = new Label
            {
                Text = caption,
                Font = strong ? Theme.Semibold : Theme.Base,
                ForeColor = strong ? Theme.Text : Theme.Muted,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 5, 0, 5)
            };
            var value = new Label
            {
                Text = "",
                Font = strong ? Theme.Heading : Theme.Semibold,
                ForeColor = Theme.Text,
                AutoSize = true,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, 3, 0, 3)
            };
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
            _b = PaymentCalc.Compute(_p.BorrowFee, _p.Fine, _p.Discount.Rate);

            vFee.Text = Money(_b.BorrowFee);
            vFine.Text = Money(_b.Fine);
            nFine.Visible = vFine.Visible = _b.Fine > 0;
            nDiscount.Text = _b.DiscountRate > 0 ? "Discount (" + (_b.DiscountRate * 100m).ToString("0.##") + "%)" : "Discount";
            vDiscount.Text = _b.Discount > 0 ? "-" + Money(_b.Discount) : Money(0m);
            nVat.Text = "VAT (" + (_b.VatRate * 100m).ToString("0.##") + "%)";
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
                Result = _svc.Pay(_p.PaymentId, _accountId, method, received, reference, brand);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (InvalidOperationException ex) { lblError.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblError.ShowMessage("Could not record the payment: " + ex.Message, false); }
        }
    }
}