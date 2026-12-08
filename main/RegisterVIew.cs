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

        public int AccountId { get; set; }

        private readonly ClientService _clients = new ClientService();
        private InputBox txtCode, txtFirst, txtLast, txtContact, txtEmail, txtBirth;
        private SelectBox cboGender, cboType;
        private AlertLabel lblResult;
        private PictureBox picPhoto;
        private Image _photoImage;        // chosen photo, saved under the client code after registering
        private Toggle tgConsent;

        public RegisterView()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            Font = Theme.Base;
            AutoScroll = true;
            AutoScrollMinSize = new Size(720, 1180);

            var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Padding = new Padding(0, 28, 0, 28) };
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 680F));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 1120F));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(36, 32, 36, 28) };
            outer.Controls.Add(card, 1, 0);

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 20 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            for (int i = 0; i < 20; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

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

            // ---- photo (optional) ----
            picPhoto = new PictureBox { Size = new Size(120, 120), SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.PrimarySoft, Margin = new Padding(0, 0, 18, 0) };
            var btnPhoto = new RButton("Upload photo", BtnKind.Secondary) { MinimumSize = new Size(150, 42), Margin = new Padding(0, 0, 0, 8) };
            btnPhoto.Click += BtnPhoto_Click;
            var btnRemovePhoto = new RButton("Remove photo", BtnKind.Secondary) { MinimumSize = new Size(150, 42), Margin = new Padding(0, 0, 0, 8) };
            btnRemovePhoto.Click += delegate { ClearPhoto(); };
            var photoHint = new Label { Text = "JPG or PNG, up to 5 MB. Optional.", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true };
            var photoButtons = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = new Padding(0) };
            photoButtons.Controls.Add(btnPhoto);
            photoButtons.Controls.Add(btnRemovePhoto);
            photoButtons.Controls.Add(photoHint);
            var photoRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 4) };
            photoRow.Controls.Add(picPhoto);
            photoRow.Controls.Add(photoButtons);

            // ---- data privacy consent (required) ----
            tgConsent = new Toggle { Text = "The client consents to their personal data being collected and stored", Anchor = AnchorStyles.Left, Margin = new Padding(0, 14, 0, 0) };
            var consentNote = new Label
            {
                Text = "In line with the Data Privacy Act of 2012 (RA 10173), the library keeps the client's name, contact details, birthdate and photo only to manage their subscription. Ask for their consent before registering.",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = true,
                MaximumSize = new Size(590, 0),
                Margin = new Padding(2, 6, 0, 4)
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
            Put(t, Theme.Caption("Photo"), 0, 14, 2);
            Put(t, photoRow, 0, 15, 2);
            Put(t, tgConsent, 0, 16, 2);
            Put(t, consentNote, 0, 17, 2);
            Put(t, btn, 0, 18, 2);
            Put(t, lblResult, 0, 19, 2);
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

        private void BtnPhoto_Click(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog { Title = "Choose the client's photo", Filter = "Images (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var img = ClientPhotos.ReadImage(dlg.FileName);
                    ClearPhoto();
                    _photoImage = img;
                    picPhoto.Image = img;
                    lblResult.Clear();
                }
                catch (InvalidOperationException ex) { lblResult.ShowMessage(ex.Message, false); }
            }
        }

        private void ClearPhoto()
        {
            picPhoto.Image = null;
            if (_photoImage != null) { _photoImage.Dispose(); _photoImage = null; }
        }

        private void BtnRegister_Click(object sender, EventArgs e)
        {
            lblResult.Clear();
            if (!tgConsent.Checked)
            { lblResult.ShowMessage("Please confirm that the client consents to their personal data being collected and stored.", false); return; }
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

                string photoNote = "";
                if (_photoImage != null)
                {
                    try { ClientPhotos.Save(saved, _photoImage); }
                    catch (Exception ex) { photoNote = "   (photo not saved: " + ex.Message + ")"; }
                }

                var c = _clients.FindByCode(saved);
                lblResult.ShowMessage("Registered " + txtFirst.Text.Trim() + " " + txtLast.Text.Trim() + ".  Client code: " + saved +
                                      (c != null ? "   (valid until " + c.ExpirationDate.ToString("MMM dd, yyyy") + ")" : "") +
                                      (c != null && PaymentCalc.DiscountFor(c.Birthdate, c.ClientType).Rate > 0 ? "   [" + PaymentCalc.DiscountFor(c.Birthdate, c.ClientType).Name + " discount]" : "") + photoNote, true);

                string fullName = txtFirst.Text.Trim() + " " + txtLast.Text.Trim();
                txtCode.Clear(); txtFirst.Clear(); txtLast.Clear(); txtContact.Clear(); txtEmail.Clear();
                cboGender.SelectedIndex = -1;
                txtBirth.Clear(); cboType.SelectedIndex = 0;
                ClearPhoto(); tgConsent.Checked = false;
                txtCode.Focus();
                if (ClientRegistered != null) ClientRegistered(saved);

                CollectRegistrationFee(saved, fullName);
                if (c != null) OfferToPrintCard(c);
            }
            catch (InvalidOperationException ex) { lblResult.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblResult.ShowMessage("Registration failed: " + ex.Message, false); }
        }

        // Charges the (non-discounted, VAT-inclusive) registration fee right after signing the client up.
        private void CollectRegistrationFee(string clientCode, string clientName)
        {
            using (var pay = new FeePaymentForm(clientCode, clientName, "registration", AccountId))
            {
                if (pay.ShowDialog(FindForm()) == DialogResult.OK && pay.Result != null)
                {
                    using (var receipt = new FeeReceiptForm(pay.Result)) receipt.ShowDialog(FindForm());
                }
                else
                {
                    MessageBox.Show("The registration fee was not collected. You can collect it later from the Clients tab.", "BookRow");
                }
            }
        }

        private void OfferToPrintCard(Client c)
        {
            var r = MessageBox.Show("Print this client's library card now?", "BookRow", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r == DialogResult.Yes)
            {
                using (var card = new ClientCardForm(c)) card.ShowDialog(FindForm());
            }
        }
    }
}