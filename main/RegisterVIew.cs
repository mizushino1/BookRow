using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace main
{
    // Librarian: register a new subscriber. The client code can be scanned, typed by hand, or left blank (auto).
    public class RegisterView : UserControl
    {
        public event Action<string> ClientRegistered;

        private readonly ClientService _clients = new ClientService();
        private InputBox txtCode, txtFirst, txtLast, txtContact, txtEmail, txtBirth;
        private SelectBox cboGender, cboType;
        private AlertLabel lblResult;

        public RegisterView()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            Font = Theme.Base;
            AutoScroll = true;
            AutoScrollMinSize = new Size(720, 900);

            var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Padding = new Padding(0, 28, 0, 28) };
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 680F));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 840F));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(36, 32, 36, 28) };
            outer.Controls.Add(card, 1, 0);

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 16 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            for (int i = 0; i < 16; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            txtCode = Field("Scan the library card or type a code (optional)");
            txtCode.MaxLength = 20;
            txtFirst = Field("e.g. Juan");
            txtLast = Field("e.g. Dela Cruz");
            txtContact = Field("09xx xxx xxxx");
            txtEmail = Field("name@example.com");
            cboGender = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Placeholder = "Select gender", Margin = new Padding(0, 0, 8, 4) };
            cboGender.Items.AddRange(new object[] { "Male", "Female", "Other", "Prefer not to say" });
            txtBirth = Field("YYYY-MM-DD");
            txtBirth.Margin = new Padding(0, 0, 8, 4);
            cboType = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Placeholder = "Select type", Margin = new Padding(8, 0, 0, 4) };
            cboType.Items.AddRange(ClientService.TypeLabels);
            cboType.SelectedIndex = 0;

            txtFirst.Margin = new Padding(0, 0, 8, 4); txtLast.Margin = new Padding(8, 0, 0, 4);
            txtContact.Margin = new Padding(8, 0, 0, 4);
            txtCode.Margin = new Padding(0, 0, 0, 4); txtEmail.Margin = new Padding(0, 0, 0, 4);

            var hint = new Label
            {
                Text = "Leave it blank and a code such as C0007 is generated for you. Press Enter to jump to the next field.",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = true,
                MaximumSize = new Size(590, 0),
                Margin = new Padding(2, 2, 0, 4)
            };

            var birthHint = new Label
            {
                Text = "Senior citizens (60 and over) get their discount from the birthdate. Choose Student or PWD for those clients.",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = true,
                MaximumSize = new Size(590, 0),
                Margin = new Padding(2, 2, 0, 4)
            };

            var btn = new RButton("Register subscriber", BtnKind.Primary) { Anchor = AnchorStyles.Left, MinimumSize = new Size(220, 50), Margin = new Padding(0, 20, 0, 0) };
            btn.Click += BtnRegister_Click;
            lblResult = new AlertLabel { MaximumSize = new Size(600, 0) };

            // Enter moves to the next field (nice with a barcode scanner that ends with Enter)
            txtCode.KeyDown += (s, e) => Next(e, txtFirst);
            txtFirst.KeyDown += (s, e) => Next(e, txtLast);
            txtLast.KeyDown += (s, e) => Next(e, txtContact);
            txtContact.KeyDown += (s, e) => Next(e, txtEmail);
            txtEmail.KeyDown += (s, e) => Next(e, txtBirth);
            txtBirth.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { BtnRegister_Click(null, null); e.SuppressKeyPress = true; } };

            Put(t, Theme.HeadingLabel("Register a new subscriber"), 0, 0, 2);
            Put(t, Theme.MutedLabel("Add the borrower's details so they can start borrowing books."), 0, 1, 2);
            Put(t, Theme.Caption("Client code (scan or type)"), 0, 2, 2);
            Put(t, txtCode, 0, 3, 2);
            Put(t, hint, 0, 4, 2);
            Put(t, Theme.Caption("First name"), 0, 5, 1); Put(t, Theme.Caption("Last name"), 1, 5, 1);
            Put(t, txtFirst, 0, 6, 1); Put(t, txtLast, 1, 6, 1);
            Put(t, Theme.Caption("Gender"), 0, 7, 1); Put(t, Theme.Caption("Contact number"), 1, 7, 1);
            Put(t, cboGender, 0, 8, 1); Put(t, txtContact, 1, 8, 1);
            Put(t, Theme.Caption("Email"), 0, 9, 2);
            Put(t, txtEmail, 0, 10, 2);
            Put(t, Theme.Caption("Birthdate (YYYY-MM-DD)"), 0, 11, 1); Put(t, Theme.Caption("Client type"), 1, 11, 1);
            Put(t, txtBirth, 0, 12, 1); Put(t, cboType, 1, 12, 1);
            Put(t, birthHint, 0, 13, 2);
            Put(t, btn, 0, 14, 2);
            Put(t, lblResult, 0, 15, 2);
            card.Controls.Add(t);

            Controls.Add(outer);
        }

        private static InputBox Field(string placeholder)
        {
            var b = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            b.SetPlaceholder(placeholder);
            return b;
        }

        private static void Next(KeyEventArgs e, InputBox target)
        {
            if (e.KeyCode == Keys.Enter) { target.Focus(); e.SuppressKeyPress = true; }
        }

        private static void Put(TableLayoutPanel t, Control c, int col, int row, int span)
        {
            t.Controls.Add(c, col, row);
            if (span > 1) t.SetColumnSpan(c, span);
        }

        private void BtnRegister_Click(object sender, EventArgs e)
        {
            lblResult.Clear();
            string code = txtCode.Text.Trim();
            if (code.Length > 0 && !Regex.IsMatch(code, "^[A-Za-z0-9_-]{3,20}$"))
            { lblResult.ShowMessage("The client code should be 3 to 20 letters, numbers, - or _.", false); return; }
            if (string.IsNullOrWhiteSpace(txtFirst.Text) || string.IsNullOrWhiteSpace(txtLast.Text))
            { lblResult.ShowMessage("First name and last name are required.", false); return; }
            if (txtEmail.Text.Trim().Length > 0 && !txtEmail.Text.Contains("@"))
            { lblResult.ShowMessage("That email address doesn't look right.", false); return; }
            DateTime? birth;
            string birthError = ClientService.ParseBirthdate(txtBirth.Text, out birth);
            if (birthError != null) { lblResult.ShowMessage(birthError, false); return; }

            try
            {
                string saved = _clients.Register(new Client
                {
                    ClientCode = code,
                    FirstName = txtFirst.Text.Trim(),
                    LastName = txtLast.Text.Trim(),
                    Gender = cboGender.SelectedItem as string,
                    ContactNumber = txtContact.Text.Trim().Length == 0 ? null : txtContact.Text.Trim(),
                    Email = txtEmail.Text.Trim().Length == 0 ? null : txtEmail.Text.Trim(),
                    Birthdate = birth,
                    ClientType = ClientService.Types[Math.Max(0, cboType.SelectedIndex)]
                });

                var c = _clients.FindByCode(saved);
                lblResult.ShowMessage("Registered " + txtFirst.Text.Trim() + " " + txtLast.Text.Trim() + ".  Client code: " + saved +
                                      (c != null ? "   (valid until " + c.ExpirationDate.ToString("MMM dd, yyyy") + ")" : "") +
                                      (c != null && PaymentCalc.DiscountFor(c.Birthdate, c.ClientType).Rate > 0 ? "   [" + PaymentCalc.DiscountFor(c.Birthdate, c.ClientType).Name + " discount]" : ""), true);

                txtCode.Clear(); txtFirst.Clear(); txtLast.Clear(); txtContact.Clear(); txtEmail.Clear();
                cboGender.SelectedIndex = -1;
                txtBirth.Clear(); cboType.SelectedIndex = 0;
                txtCode.Focus();
                if (ClientRegistered != null) ClientRegistered(saved);
            }
            catch (InvalidOperationException ex) { lblResult.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblResult.ShowMessage("Registration failed: " + ex.Message, false); }
        }
    }
}