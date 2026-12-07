using System;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    // Librarian: validate borrower -> scan or type barcode -> checkout / return (follows the sequence diagrams)
    public class CirculationView : UserControl
    {
        public event Action LoanChanged;
        public int AccountId { get; set; }

        private readonly CirculationController _circ = new CirculationController();
        private Client _client;

        private InputBox txtClient, txtBarcode;
        private Avatar avatar;
        private Label lblName, lblStatus;
        private RButton btnCheckout, btnReturn, btnPayFines;
        private ListView log;
        private ColumnHeader colMsg;

        public CirculationView()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            Font = Theme.Base;
            AutoScroll = true;
            AutoScrollMinSize = new Size(900, 640);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(32, 24, 32, 28) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 84F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var titles = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Anchor = AnchorStyles.Left };
            titles.Controls.Add(new Label { Text = "Circulation", Font = Theme.Title, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0) });
            titles.Controls.Add(new Label { Text = "Check who is borrowing, then scan or type the book barcode.", Font = Theme.Base, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(2, 2, 0, 0) });
            root.Controls.Add(titles, 0, 0);
            root.SetColumnSpan(titles, 2);

            // ---- left: two step cards ----
            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0, 0, 20, 0) };
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 290F));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 250F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            left.Controls.Add(BuildBorrowerCard(), 0, 0);
            left.Controls.Add(BuildBookCard(), 0, 1);

            // ---- right: activity ----
            var logCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(28, 24, 28, 20) };
            var lt = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            lt.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            lt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            lt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            lt.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            lt.Controls.Add(Theme.HeadingLabel("Activity"), 0, 0);
            lt.Controls.Add(Theme.MutedLabel("Checkouts and returns from this session."), 0, 1);

            log = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                BorderStyle = BorderStyle.None,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                Font = Theme.Base,
                BackColor = Theme.Surface,
                SmallImageList = new ImageList { ImageSize = new Size(1, 44) }   // taller rows
            };
            log.Columns.Add("Time", 110);
            log.Columns.Add("Result", 90);
            colMsg = log.Columns.Add("Details", 400);
            log.Resize += delegate { colMsg.Width = Math.Max(200, log.ClientSize.Width - 210); };
            lt.Controls.Add(log, 0, 2);
            logCard.Controls.Add(lt);

            root.Controls.Add(left, 0, 1);
            root.Controls.Add(logCard, 1, 1);
            Controls.Add(root);

            UpdateButtons();
        }

        private Control BuildBorrowerCard()
        {
            var card = new Card { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 18), Padding = new Padding(28, 24, 28, 20) };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < 4; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            txtClient = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            txtClient.SetPlaceholder("Scan or type the client code");
            txtClient.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { Validate_Click(null, null); e.SuppressKeyPress = true; } };
            var btn = new RButton("Validate", BtnKind.Secondary) { Anchor = AnchorStyles.Left, Margin = new Padding(10, 0, 0, 0), MinimumSize = new Size(100, 46) };
            btn.Click += Validate_Click;

            avatar = new Avatar { Initial = "?", FillColor = Theme.BorderStrong, Margin = new Padding(0, 0, 14, 0), Anchor = AnchorStyles.Left };
            lblName = new Label { Text = "No borrower selected", Font = Theme.Heading, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0) };
            lblStatus = new Label
            {
                Text = "",
                Font = Theme.Small,
                AutoSize = true,
                Padding = new Padding(10, 4, 10, 4),
                MaximumSize = new Size(330, 0),
                Margin = new Padding(0, 6, 0, 0),
                Visible = false
            };
            var info = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Anchor = AnchorStyles.Left };
            info.Controls.Add(lblName);
            info.Controls.Add(lblStatus);
            var chip = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 22, 0, 0) };
            chip.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            chip.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            chip.Controls.Add(avatar, 0, 0);
            chip.Controls.Add(info, 1, 0);

            var h = Theme.HeadingLabel("1.  Borrower");
            t.Controls.Add(h, 0, 0); t.SetColumnSpan(h, 2);
            var cap = Theme.Caption("Client ID / code");
            t.Controls.Add(cap, 0, 1); t.SetColumnSpan(cap, 2);
            t.Controls.Add(txtClient, 0, 2);
            btnPayFines = new RButton("Pay dues", BtnKind.Primary) { MinimumSize = new Size(110, 46), Margin = new Padding(8, 0, 0, 0), Visible = false };
            btnPayFines.Click += PayFines_Click;
            var btnRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Left, Margin = new Padding(0) };
            btnRow.Controls.Add(btn);
            btnRow.Controls.Add(btnPayFines);
            t.Controls.Add(btnRow, 1, 2);
            t.Controls.Add(chip, 0, 3); t.SetColumnSpan(chip, 2);
            card.Controls.Add(t);
            return card;
        }

        private Control BuildBookCard()
        {
            var card = new Card { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(28, 24, 28, 20) };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            for (int i = 0; i < 4; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            txtBarcode = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            txtBarcode.SetPlaceholder("Scan or type the book barcode");
            txtBarcode.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { Checkout_Click(null, null); e.SuppressKeyPress = true; } };

            btnCheckout = new RButton("Checkout", BtnKind.Primary) { Dock = DockStyle.Fill, MinimumSize = new Size(0, 48), Margin = new Padding(0, 16, 6, 0) };
            btnCheckout.Click += Checkout_Click;
            btnReturn = new RButton("Return", BtnKind.Secondary) { Dock = DockStyle.Fill, MinimumSize = new Size(0, 48), Margin = new Padding(6, 16, 0, 0) };
            btnReturn.Click += Return_Click;

            var h = Theme.HeadingLabel("2.  Book");
            t.Controls.Add(h, 0, 0); t.SetColumnSpan(h, 2);
            var cap = Theme.Caption("Book barcode (Enter = checkout)");
            t.Controls.Add(cap, 0, 1); t.SetColumnSpan(cap, 2);
            t.Controls.Add(txtBarcode, 0, 2); t.SetColumnSpan(txtBarcode, 2);
            t.Controls.Add(btnCheckout, 0, 3);
            t.Controls.Add(btnReturn, 1, 3);
            card.Controls.Add(t);
            return card;
        }

        public void SetClientCode(string code)
        {
            txtClient.Text = code;
            Validate_Click(null, null);
        }

        public void Reset()
        {
            _client = null;
            txtClient.Clear();
            txtBarcode.Clear();
            ShowBorrower("?", Theme.BorderStrong, "No borrower selected", Theme.Muted, null, true);
            log.Items.Clear();
            btnPayFines.Visible = false;
            UpdateButtons();
        }

        private void UpdateButtons() { btnCheckout.Enabled = _client != null; }

        private void ShowBorrower(string initial, Color avatarColor, string name, Color nameColor, string status, bool statusOk)
        {
            avatar.Initial = initial;
            avatar.FillColor = avatarColor;
            lblName.Text = name;
            lblName.ForeColor = nameColor;
            if (string.IsNullOrEmpty(status)) { lblStatus.Visible = false; return; }
            lblStatus.Text = status;
            lblStatus.ForeColor = statusOk ? Theme.Success : Theme.Danger;
            lblStatus.BackColor = statusOk ? Theme.SuccessSoft : Theme.DangerSoft;
            lblStatus.Visible = true;
        }

        private void Validate_Click(object sender, EventArgs e)
        {
            string code = txtClient.Text.Trim();
            if (code.Length == 0) return;
            try
            {
                var r = _circ.ValidateBorrower(code, out _client);
                if (r.Success)
                {
                    ShowBorrower(_client.FirstName, Theme.Primary, _client.FullName, Theme.Text,
                        "Active until " + _client.ExpirationDate.ToString("MMM dd, yyyy"), true);
                    RefreshFines();
                    txtBarcode.Focus();
                }
                else
                {
                    _client = null;
                    btnPayFines.Visible = false;
                    ShowBorrower("!", Theme.Danger, "Cannot lend", Theme.Danger, r.Message, false);
                    AddLog(false, r.Message);
                }
            }
            catch (Exception ex) { MessageBox.Show("Error: " + ex.Message, "BookRow"); }
            UpdateButtons();
        }

        private void Checkout_Click(object sender, EventArgs e)
        {
            if (_client == null) { MessageBox.Show("Validate the borrower first.", "BookRow"); return; }
            string barcode = txtBarcode.Text.Trim();
            if (barcode.Length == 0) return;
            try
            {
                var r = _circ.CheckoutBook(_client.ClientCode, barcode, AccountId);
                AddLog(r.Success, _client.FullName + ": " + r.Message + "  [" + barcode + "]");
                txtBarcode.Clear();
                txtBarcode.Focus();
                if (r.Success) ShowReceipt(barcode, false, 0m);
                if (r.Success && LoanChanged != null) LoanChanged();
            }
            catch (Exception ex) { MessageBox.Show("Checkout failed: " + ex.Message, "BookRow"); }
        }

        private void Return_Click(object sender, EventArgs e)
        {
            string barcode = txtBarcode.Text.Trim();
            if (barcode.Length == 0) return;
            try
            {
                var r = _circ.ReturnBook(barcode, AccountId);
                AddLog(r.Success, r.Message + "  [" + barcode + "]");
                txtBarcode.Clear();
                txtBarcode.Focus();
                if (r.Success)
                {
                    if (r.PaymentId > 0)
                    {
                        // Every return: the borrowing fee (and any fine) is collected first; the receipt only appears after payment.
                        var p = new PaymentService().GetPending(r.PaymentId);
                        if (p != null) CollectPayment(p);
                    }
                    else ShowReceipt(barcode, true, 0m);
                    RefreshFines();
                }
                if (r.Success && LoanChanged != null) LoanChanged();
            }
            catch (Exception ex) { MessageBox.Show("Return failed: " + ex.Message, "BookRow"); }
        }

        // Opens the printable receipt for the loan that was just created or closed.
        private void ShowReceipt(string barcode, bool isReturn, decimal fine, int loanId = 0)
        {
            try
            {
                var data = new ReceiptService().Build(barcode, AccountId, isReturn, fine, loanId);
                if (data == null) return;
                using (var f = new ReceiptForm(data)) f.ShowDialog(this);
            }
            catch (Exception ex) { MessageBox.Show("Could not show the receipt: " + ex.Message, "BookRow"); }
        }

        // Opens the payment screen. Only a confirmed payment leads to the receipt.
        private bool CollectPayment(PendingPayment p)
        {
            try
            {
                PaymentBreakdown paid = null;
                using (var f = new PaymentForm(p, AccountId))
                    if (f.ShowDialog(this) == DialogResult.OK) paid = f.Result;

                if (paid == null)
                {
                    AddLog(false, "Payment not collected yet: " + (p.BorrowFee + p.Fine).ToString("N2") + " for " + p.ClientName + "  [" + p.Barcode + "]. Use Pay dues to settle it.");
                    return false;
                }
                AddLog(true, p.ClientName + ": payment received, total " + paid.Total.ToString("N2") + "  [" + p.Barcode + "]");
                ShowReceipt(p.Barcode, true, p.Fine, p.LoanId);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("The payment screen failed: " + ex.Message + "\nThe fine is still unpaid.", "BookRow");
                return false;
            }
        }

        // Shows the Pay dues button (and the unpaid total) while the selected borrower owes something.
        private void RefreshFines()
        {
            btnPayFines.Visible = false;
            if (_client == null) return;
            try
            {
                int n; decimal total;
                new PaymentService().PendingFor(_client.ClientCode, out n, out total);
                if (n > 0)
                {
                    btnPayFines.Text = n == 1 ? "Pay dues" : "Pay dues (" + n + ")";
                    btnPayFines.Visible = true;
                    ShowBorrower(_client.FirstName, Theme.Primary, _client.FullName, Theme.Text,
                        "Unpaid dues: " + total.ToString("N2") + " (before discount and VAT)", false);
                }
                else
                    ShowBorrower(_client.FirstName, Theme.Primary, _client.FullName, Theme.Text,
                        "Active until " + _client.ExpirationDate.ToString("MMM dd, yyyy"), true);
            }
            catch { }
        }

        private void PayFines_Click(object sender, EventArgs e)
        {
            if (_client == null) return;
            try
            {
                var p = new PaymentService().GetOldestPending(_client.ClientCode);
                if (p != null) CollectPayment(p);
                RefreshFines();
            }
            catch (Exception ex) { MessageBox.Show("Payment failed: " + ex.Message, "BookRow"); }
        }

        private void AddLog(bool ok, string message)
        {
            var item = new ListViewItem(DateTime.Now.ToString("hh:mm:ss tt"));
            item.SubItems.Add(ok ? "Success" : "Failed");
            item.SubItems.Add(message);
            item.ForeColor = ok ? Theme.Success : Theme.Danger;
            log.Items.Insert(0, item);
        }
    }
}