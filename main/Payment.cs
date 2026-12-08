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

    // What the borrower pays: borrowing fee + overdue fine -> discount -> VAT -> total.
    public class PaymentBreakdown
    {
        public decimal BorrowFee, Fine, Subtotal, DiscountRate, Discount, Net, VatRate, Vat, Total;
    }

    public static class PaymentCalc
    {
        public const decimal BorrowFee = 100m;             // standard fee for every book borrowed (charged when it is returned)
        public const decimal VatRate = 0.12m;              // 12% VAT, added on top of the discounted amount
        public const bool DiscountAppliesToFine = true;    // false = the discount only reduces the borrowing fee, not the overdue fine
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
            b.Subtotal = b.BorrowFee + b.Fine;
            decimal discountable = b.BorrowFee + (DiscountAppliesToFine ? b.Fine : 0m);
            b.Discount = Round2(discountable * discountRate);
            b.Net = b.Subtotal - b.Discount;
            b.Vat = Round2(b.Net * VatRate);
            b.Total = b.Net + b.Vat;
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
        public PaymentBreakdown Pay(int paymentId, int accountId, string method, decimal tendered)
        {
            if (Array.IndexOf(Methods, method) < 0) throw new InvalidOperationException("Choose a payment method.");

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
                          amount_tendered = @ten, change_given = @chg, payment_method = @pm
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
                    cmd.Parameters.AddWithValue("id", paymentId);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
                return b;
            }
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
        private Label capTendered, nFine, nDiscount, nVat, nChange;
        private Label vFee, vFine, vDiscount, vVat, vTotal, vChange;
        private AlertLabel lblError;
        private PaymentBreakdown _b;

        // The amounts that were charged (valid when the dialog returns OK).
        public PaymentBreakdown Result { get; private set; }

        public PaymentForm(PendingPayment p, int accountId) : base("Collect payment", 480, 740)
        {
            _p = p;
            _accountId = accountId;

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 12, Padding = new Padding(32, 26, 32, 22) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 12; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            cboMethod = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Placeholder = "Select method" };
            cboMethod.Items.AddRange(PaymentService.Methods);
            cboMethod.SelectedIndex = 0;
            txtTendered = Field("Amount received");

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
            vFee = SummaryRow(g, 0, "Borrowing fee", false, out dummy);
            vFine = SummaryRow(g, 1, "Overdue fine", false, out nFine);
            vDiscount = SummaryRow(g, 2, "Discount", false, out nDiscount);
            vVat = SummaryRow(g, 3, "VAT", false, out nVat);
            vTotal = SummaryRow(g, 4, "Total to pay", true, out dummy);
            vChange = SummaryRow(g, 5, "Change", false, out nChange);

            lblError = new AlertLabel { MaximumSize = new Size(400, 0) };

            var btnSave = new RButton("Confirm payment", BtnKind.Primary) { MinimumSize = new Size(170, 46), Margin = new Padding(0, 0, 10, 0) };
            btnSave.Click += delegate { Confirm(); };
            var btnCancel = new RButton("Cancel", BtnKind.Secondary) { MinimumSize = new Size(100, 46), Margin = new Padding(0) };
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 18, 0, 0) };
            buttons.Controls.Add(btnSave);
            buttons.Controls.Add(btnCancel);

            cboMethod.SelectedIndexChanged += delegate { Recalc(); if (txtTendered.Visible) txtTendered.Focus(); };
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
            return decimal.TryParse((s ?? "").Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out v) && v >= 0;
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
            capTendered.Visible = txtTendered.Visible = nChange.Visible = vChange.Visible = cash;
            if (cash)
            {
                decimal got;
                if (TryMoney(txtTendered.Text, out got) && got >= _b.Total) { vChange.Text = Money(got - _b.Total); vChange.ForeColor = Theme.Text; }
                else { vChange.Text = "—"; vChange.ForeColor = Theme.Muted; }
            }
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

            try
            {
                Result = _svc.Pay(_p.PaymentId, _accountId, method, received);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (InvalidOperationException ex) { lblError.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblError.ShowMessage("Could not record the payment: " + ex.Message, false); }
        }
    }
}