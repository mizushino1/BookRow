using System;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    public class Login : UserControl
    {
        public event Action<Account> LoggedIn;

        private InputBox txtUser, txtPass;
        private Toggle tgShow;
        private AlertLabel lblError;
        private RButton btnSignIn;

        public Login()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Surface;
            Font = Theme.Base;

            // Split screen like a website: brand panel on the left, form on the right
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.Controls.Add(BuildHero(), 0, 0);
            root.Controls.Add(BuildForm(), 1, 0);
            Controls.Add(root);

            VisibleChanged += delegate { if (Visible) txtUser.Focus(); };
        }

        private Control BuildHero()
        {
            var hero = new GradientPanel { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(56, 36, 56, 32) };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));

            var brand = new BrandMark { TextColor = Color.White, BackColor = Color.Transparent, Anchor = AnchorStyles.Left };

            var mid = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                BackColor = Color.Transparent
            };
            mid.Controls.Add(new Label
            {
                Text = "Run your library\nwithout the paperwork.",
                Font = new Font("Segoe UI Semibold", 30F),
                ForeColor = Color.White,
                AutoSize = true,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 0, 16)
            });
            mid.Controls.Add(new Label
            {
                Text = "Search the catalog, register borrowers, lend and return books in a few clicks.",
                Font = new Font("Segoe UI", 12F),
                ForeColor = Color.FromArgb(224, 231, 255),
                AutoSize = true,
                MaximumSize = new Size(460, 0),
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 0, 22)
            });
            foreach (var f in new[] { "Scan barcodes or type codes by hand", "Overdue fines calculated automatically", "Live availability for every copy" })
            {
                mid.Controls.Add(new Label
                {
                    Text = "✓   " + f,
                    Font = new Font("Segoe UI", 11F),
                    ForeColor = Color.White,
                    AutoSize = true,
                    BackColor = Color.Transparent,
                    Margin = new Padding(0, 0, 0, 8)
                });
            }

            var foot = new Label
            {
                Text = "BookRow · Library circulation system",
                Font = Theme.Small,
                ForeColor = Color.FromArgb(199, 210, 254),
                AutoSize = true,
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Left
            };

            t.Controls.Add(brand, 0, 0);
            t.Controls.Add(mid, 0, 1);
            t.Controls.Add(foot, 0, 2);
            hero.Controls.Add(t);
            return hero;
        }

        private Control BuildForm()
        {
            var right = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = new Padding(0) };

            var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 3 };
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 410F));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 520F));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

            var f = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 10 };
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 10; i++) f.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var title = new Label { Text = "Welcome back", Font = new Font("Segoe UI Semibold", 26F), ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
            var sub = new Label { Text = "Sign in to manage borrowing and returns.", Font = Theme.Base, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, 0, 0, 18) };

            txtUser = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            txtUser.SetPlaceholder("Enter your username");
            txtPass = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, UseSystemPasswordChar = true };
            txtPass.SetPlaceholder("Enter your password");

            tgShow = new Toggle { Text = "Show password", Anchor = AnchorStyles.Left, Margin = new Padding(0, 12, 0, 0) };
            tgShow.CheckedChanged += delegate { txtPass.UseSystemPasswordChar = !tgShow.Checked; };

            lblError = new AlertLabel { MaximumSize = new Size(410, 0) };

            btnSignIn = new RButton("Sign in", BtnKind.Primary) { Dock = DockStyle.Fill, MinimumSize = new Size(0, 50), Margin = new Padding(0, 20, 0, 0) };
            btnSignIn.Click += delegate { DoLogin(); };

            var hint = new Label
            {
                Text = "Just looking for a book? Open the Search books tab, no sign-in needed.",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = true,
                MaximumSize = new Size(380, 0),
                Margin = new Padding(0, 22, 0, 0)
            };

            txtUser.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { txtPass.Focus(); e.SuppressKeyPress = true; } };
            txtPass.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { DoLogin(); e.SuppressKeyPress = true; } };

            f.Controls.Add(title, 0, 0);
            f.Controls.Add(sub, 0, 1);
            f.Controls.Add(Theme.Caption("Username"), 0, 2);
            f.Controls.Add(txtUser, 0, 3);
            f.Controls.Add(Theme.Caption("Password"), 0, 4);
            f.Controls.Add(txtPass, 0, 5);
            f.Controls.Add(tgShow, 0, 6);
            f.Controls.Add(lblError, 0, 7);
            f.Controls.Add(btnSignIn, 0, 8);
            f.Controls.Add(hint, 0, 9);

            outer.Controls.Add(f, 1, 1);
            right.Controls.Add(outer);
            return right;
        }

        public void Reset()
        {
            txtUser.Clear();
            txtPass.Clear();
            tgShow.Checked = false;
            lblError.Clear();
        }

        private void DoLogin()
        {
            lblError.Clear();
            if (string.IsNullOrWhiteSpace(txtUser.Text) || txtPass.Text.Length == 0)
            {
                lblError.ShowMessage("Enter your username and password.", false);
                return;
            }

            btnSignIn.Enabled = false;
            btnSignIn.Text = "Signing in...";
            Cursor = Cursors.WaitCursor;
            try
            {
                var account = AuthService.Authenticate(txtUser.Text, txtPass.Text);
                if (account == null)
                {
                    lblError.ShowMessage("Incorrect username or password.", false);
                    txtPass.SelectAll();
                    txtPass.Focus();
                    return;
                }
                txtPass.Clear();
                if (LoggedIn != null) LoggedIn(account);
            }
            catch (Exception ex)
            {
                lblError.ShowMessage("Could not reach the database: " + ex.Message, false);
            }
            finally
            {
                btnSignIn.Enabled = true;
                btnSignIn.Text = "Sign in";
                Cursor = Cursors.Default;
            }
        }
    }
}