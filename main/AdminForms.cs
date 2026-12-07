using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace main
{
    // Shared look for the small admin dialogs (Esc closes, centered on the main window).
    public class ModalForm : Form
    {
        public ModalForm(string title, int width, int height)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(width, height);
            BackColor = Theme.Surface;
            Font = Theme.Base;
            AutoScroll = true;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected static InputBox Field(string placeholder)
        {
            var b = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            b.SetPlaceholder(placeholder);
            return b;
        }

        protected static void Put(TableLayoutPanel t, Control c, int col, int row, int span)
        {
            t.Controls.Add(c, col, row);
            if (span > 1) t.SetColumnSpan(c, span);
        }

        protected static void EnterTo(InputBox from, Action next)
        {
            from.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { next(); e.SuppressKeyPress = true; } };
        }
    }

    // ---------------------------------------------------------------- Accounts
    // Add (existing == null) or edit a staff account.
    public class AccountEditForm : ModalForm
    {
        private readonly Account _existing;
        private readonly bool _isSelf;
        private InputBox txtUser, txtPass, txtConfirm;
        private SelectBox cboRole;
        private AlertLabel lblError;

        public AccountEditForm(Account existing, int currentAccountId)
            : base(existing == null ? "Add account" : "Edit account", 460, 640)
        {
            _existing = existing;
            _isSelf = existing != null && existing.Id == currentAccountId;

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 12, Padding = new Padding(32, 28, 32, 24) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 12; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            txtUser = Field("e.g. maria.santos");
            txtPass = Field(existing == null ? "At least " + AuthService.MinPasswordLength + " characters" : "Leave blank to keep the current password");
            txtPass.UseSystemPasswordChar = true;
            txtConfirm = Field("Type the password again");
            txtConfirm.UseSystemPasswordChar = true;
            cboRole = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Placeholder = "Select role" };
            cboRole.Items.AddRange(new object[] { "admin", "librarian" });

            if (existing != null)
            {
                txtUser.Text = existing.Username;
                cboRole.SelectedIndex = existing.Role == "admin" ? 0 : 1;
            }
            else cboRole.SelectedIndex = 1;

            lblError = new AlertLabel { MaximumSize = new Size(390, 0) };

            var btnSave = new RButton(existing == null ? "Create account" : "Save changes", BtnKind.Primary) { MinimumSize = new Size(150, 46), Margin = new Padding(0, 0, 10, 0) };
            btnSave.Click += delegate { Save(); };
            var btnCancel = new RButton("Cancel", BtnKind.Secondary) { MinimumSize = new Size(100, 46), Margin = new Padding(0) };
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 18, 0, 0) };
            buttons.Controls.Add(btnSave);
            buttons.Controls.Add(btnCancel);

            EnterTo(txtUser, delegate { txtPass.Focus(); });
            EnterTo(txtPass, delegate { txtConfirm.Focus(); });
            EnterTo(txtConfirm, Save);

            int r = 0;
            t.Controls.Add(Theme.HeadingLabel(existing == null ? "New staff account" : "Edit " + existing.Username), 0, r++);
            t.Controls.Add(Theme.MutedLabel(existing == null ? "Create a login for a librarian or another admin." : "Change the username or role, or set a new password."), 0, r++);
            t.Controls.Add(Theme.Caption("Username"), 0, r++);
            t.Controls.Add(txtUser, 0, r++);
            t.Controls.Add(Theme.Caption(existing == null ? "Password" : "New password (optional)"), 0, r++);
            t.Controls.Add(txtPass, 0, r++);
            t.Controls.Add(Theme.Caption("Confirm password"), 0, r++);
            t.Controls.Add(txtConfirm, 0, r++);
            t.Controls.Add(Theme.Caption("Role"), 0, r++);
            t.Controls.Add(cboRole, 0, r++);
            if (_isSelf)
            {
                cboRole.Enabled = false;
                t.Controls.Add(lblError, 0, r++);
                t.Controls.Add(new Label { Text = "You can't change the role of the account you are signed in with.", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(390, 0), Margin = new Padding(2, 4, 0, 0) }, 0, r++);
            }
            else t.Controls.Add(lblError, 0, r++);
            t.Controls.Add(buttons, 0, r++);
            Controls.Add(t);

            Shown += delegate { txtUser.Focus(); };
        }

        private void Save()
        {
            lblError.Clear();
            string user = txtUser.Text.Trim();
            string pass = txtPass.Text;
            string role = cboRole.SelectedItem as string;

            if (_existing == null && pass.Length == 0) { lblError.ShowMessage("Enter a password.", false); return; }
            if (pass != txtConfirm.Text) { lblError.ShowMessage("The two passwords don't match.", false); return; }

            try
            {
                if (_existing == null) AuthService.CreateAccount(user, pass, role);
                else AuthService.UpdateAccount(_existing.Id, user, role, pass);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (InvalidOperationException ex) { lblError.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblError.ShowMessage("Could not save the account: " + ex.Message, false); }
        }
    }

    // ---------------------------------------------------------------- Clients
    // Add (existing == null) or edit a registered client.
    public class ClientEditForm : ModalForm
    {
        private readonly Client _existing;
        private readonly ClientService _clients = new ClientService();
        private InputBox txtCode, txtFirst, txtLast, txtContact, txtEmail, txtBirth;
        private SelectBox cboGender, cboStatus, cboType;
        private DateTimePicker dtpExpires;
        private AlertLabel lblError;

        public ClientEditForm(Client existing)
            : base(existing == null ? "Add client" : "Edit client", 620, 780)
        {
            _existing = existing;

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 16, Padding = new Padding(32, 28, 32, 24) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            for (int i = 0; i < 16; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            txtCode = Field("Scan or type a code (optional)");
            txtCode.MaxLength = 20;
            txtFirst = Field("e.g. Juan");
            txtLast = Field("e.g. Dela Cruz");
            txtContact = Field("09xx xxx xxxx");
            txtEmail = Field("name@example.com");
            cboGender = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Placeholder = "Select gender" };
            cboGender.Items.AddRange(new object[] { "Male", "Female", "Other", "Prefer not to say" });
            cboStatus = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Placeholder = "Select status" };
            cboStatus.Items.AddRange(ClientService.Statuses);
            txtBirth = Field("YYYY-MM-DD");
            txtBirth.Margin = new Padding(0, 0, 8, 4);
            cboType = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Placeholder = "Select type", Margin = new Padding(8, 0, 0, 4) };
            cboType.Items.AddRange(ClientService.TypeLabels);
            cboType.SelectedIndex = 0;
            dtpExpires = new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "MMM dd, yyyy",
                Font = Theme.Base,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(8, 8, 0, 4)
            };

            txtFirst.Margin = new Padding(0, 0, 8, 4); txtLast.Margin = new Padding(8, 0, 0, 4);
            cboGender.Margin = new Padding(0, 0, 8, 4); txtContact.Margin = new Padding(8, 0, 0, 4);
            cboStatus.Margin = new Padding(0, 0, 8, 4);
            txtCode.Margin = new Padding(0, 0, 0, 4); txtEmail.Margin = new Padding(0, 0, 0, 4);

            if (existing != null)
            {
                txtFirst.Text = existing.FirstName;
                txtLast.Text = existing.LastName;
                txtContact.Text = existing.ContactNumber ?? "";
                txtEmail.Text = existing.Email ?? "";
                cboGender.SelectedIndex = existing.Gender == null ? -1 : cboGender.Items.IndexOf(existing.Gender);
                cboStatus.SelectedIndex = Array.IndexOf(ClientService.Statuses, existing.Status);
                dtpExpires.Value = existing.ExpirationDate.Date;
                txtBirth.Text = existing.Birthdate.HasValue ? existing.Birthdate.Value.ToString("yyyy-MM-dd") : "";
                int ti = Array.IndexOf(ClientService.Types, existing.ClientType);
                cboType.SelectedIndex = ti < 0 ? 0 : ti;
            }

            lblError = new AlertLabel { MaximumSize = new Size(540, 0) };

            var btnSave = new RButton(existing == null ? "Register client" : "Save changes", BtnKind.Primary) { MinimumSize = new Size(150, 46), Margin = new Padding(0, 0, 10, 0) };
            btnSave.Click += delegate { Save(); };
            var btnCancel = new RButton("Cancel", BtnKind.Secondary) { MinimumSize = new Size(100, 46), Margin = new Padding(0) };
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 18, 0, 0) };
            buttons.Controls.Add(btnSave);
            buttons.Controls.Add(btnCancel);

            EnterTo(txtCode, delegate { txtFirst.Focus(); });
            EnterTo(txtFirst, delegate { txtLast.Focus(); });
            EnterTo(txtLast, delegate { txtContact.Focus(); });
            EnterTo(txtContact, delegate { txtEmail.Focus(); });
            EnterTo(txtEmail, delegate { txtBirth.Focus(); });
            EnterTo(txtBirth, Save);

            int r = 0;
            if (existing == null)
            {
                Put(t, Theme.HeadingLabel("Register a client"), 0, r++, 2);
                Put(t, Theme.MutedLabel("Leave the code blank and one such as C0007 is generated."), 0, r++, 2);
                Put(t, Theme.Caption("Client code"), 0, r++, 2);
                Put(t, txtCode, 0, r++, 2);
            }
            else
            {
                Put(t, Theme.HeadingLabel("Edit " + existing.FullName), 0, r++, 2);
                Put(t, Theme.MutedLabel("Client code " + existing.ClientCode + " (the code can't be changed)."), 0, r++, 2);
            }
            Put(t, Theme.Caption("First name"), 0, r, 1); Put(t, Theme.Caption("Last name"), 1, r++, 1);
            Put(t, txtFirst, 0, r, 1); Put(t, txtLast, 1, r++, 1);
            Put(t, Theme.Caption("Gender"), 0, r, 1); Put(t, Theme.Caption("Contact number"), 1, r++, 1);
            Put(t, cboGender, 0, r, 1); Put(t, txtContact, 1, r++, 1);
            Put(t, Theme.Caption("Email"), 0, r++, 2);
            Put(t, txtEmail, 0, r++, 2);
            Put(t, Theme.Caption("Birthdate (YYYY-MM-DD)"), 0, r, 1); Put(t, Theme.Caption("Client type"), 1, r++, 1);
            Put(t, txtBirth, 0, r, 1); Put(t, cboType, 1, r++, 1);
            if (existing != null)
            {
                Put(t, Theme.Caption("Status"), 0, r, 1); Put(t, Theme.Caption("Subscription expires"), 1, r++, 1);
                Put(t, cboStatus, 0, r, 1); Put(t, dtpExpires, 1, r++, 1);
            }
            Put(t, lblError, 0, r++, 2);
            Put(t, buttons, 0, r++, 2);
            Controls.Add(t);

            Shown += delegate { if (_existing == null) txtCode.Focus(); else txtFirst.Focus(); };
        }

        private void Save()
        {
            lblError.Clear();
            string code = txtCode.Text.Trim();
            if (_existing == null && code.Length > 0 && !Regex.IsMatch(code, "^[A-Za-z0-9_-]{3,20}$"))
            { lblError.ShowMessage("The client code should be 3 to 20 letters, numbers, - or _.", false); return; }
            if (string.IsNullOrWhiteSpace(txtFirst.Text) || string.IsNullOrWhiteSpace(txtLast.Text))
            { lblError.ShowMessage("First name and last name are required.", false); return; }
            if (txtEmail.Text.Trim().Length > 0 && !txtEmail.Text.Contains("@"))
            { lblError.ShowMessage("That email address doesn't look right.", false); return; }

            DateTime? birth;
            string birthError = ClientService.ParseBirthdate(txtBirth.Text, out birth);
            if (birthError != null) { lblError.ShowMessage(birthError, false); return; }

            var c = new Client
            {
                ClientCode = _existing == null ? code : _existing.ClientCode,
                FirstName = txtFirst.Text.Trim(),
                LastName = txtLast.Text.Trim(),
                Gender = cboGender.SelectedItem as string,
                ContactNumber = txtContact.Text.Trim().Length == 0 ? null : txtContact.Text.Trim(),
                Email = txtEmail.Text.Trim().Length == 0 ? null : txtEmail.Text.Trim(),
                Birthdate = birth,
                ClientType = ClientService.Types[Math.Max(0, cboType.SelectedIndex)]
            };

            try
            {
                if (_existing == null) _clients.Register(c);
                else
                {
                    c.Status = cboStatus.SelectedItem as string;
                    c.ExpirationDate = dtpExpires.Value.Date;
                    _clients.Update(c);
                }
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (InvalidOperationException ex) { lblError.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblError.ShowMessage("Could not save the client: " + ex.Message, false); }
        }
    }
}