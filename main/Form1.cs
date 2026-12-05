using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    public partial class Form1 : Form
    {
        private readonly Panel content = new Panel();
        private readonly FlowLayoutPanel nav = new FlowLayoutPanel();
        private FlowLayoutPanel userPanel;
        private Label lblUser;
        private Avatar userAvatar;

        private SearchView searchView;
        private Login loginView;
        private RegisterView registerView;
        private CirculationView circView;
        private AdminHomeView adminView;

        private Account _account;
        private Control _active;
        private readonly List<KeyValuePair<RButton, Control>> _tabs = new List<KeyValuePair<RButton, Control>>();

        public Form1()
        {
            InitializeComponent();
            Text = "BookRow";
            BackColor = Theme.Bg;
            MinimumSize = new Size(1000, 640);
            StartPosition = FormStartPosition.CenterScreen;

            BuildShell();
            BuildViews();
            RebuildNav();
            ShowView(searchView);
        }

        // ---------- Layout ----------
        private void BuildShell()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), Padding = new Padding(0) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            // White top bar like a website nav
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Surface,
                ColumnCount = 3,
                RowCount = 1,
                Padding = new Padding(28, 0, 28, 0),
                Margin = new Padding(0)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            header.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Border)) e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };

            var brand = new BrandMark { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 28, 0) };

            nav.AutoSize = true;
            nav.WrapContents = false;
            nav.Anchor = AnchorStyles.Left;
            nav.Margin = new Padding(0);

            userPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Visible = false, Margin = new Padding(0) };
            userAvatar = new Avatar { Margin = new Padding(0, 0, 10, 0) };
            lblUser = new Label { Text = "", Font = Theme.Semibold, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 10, 18, 0) };
            var btnLogout = new RButton("Log out", BtnKind.Secondary) { MinimumSize = new Size(96, 42), Margin = new Padding(0, 0, 0, 0) };
            btnLogout.Click += delegate { Logout(); };
            userPanel.Controls.Add(userAvatar);
            userPanel.Controls.Add(lblUser);
            userPanel.Controls.Add(btnLogout);

            header.Controls.Add(brand, 0, 0);
            header.Controls.Add(nav, 1, 0);
            header.Controls.Add(userPanel, 2, 0);

            content.Dock = DockStyle.Fill;
            content.Margin = new Padding(0);

            root.Controls.Add(header, 0, 0);
            root.Controls.Add(content, 0, 1);
            Controls.Add(root);
        }

        private void BuildViews()
        {
            searchView = new SearchView();
            loginView = new Login();
            registerView = new RegisterView();
            circView = new CirculationView();
            adminView = new AdminHomeView();

            foreach (Control v in new Control[] { searchView, loginView, registerView, circView, adminView })
            {
                v.Visible = false;
                content.Controls.Add(v);
            }

            loginView.LoggedIn += OnLoggedIn;
            registerView.ClientRegistered += code => circView.SetClientCode(code);
            circView.LoanChanged += delegate { searchView.RunSearch(); };
        }

        // ---------- Tabs ----------
        private void RebuildNav()
        {
            nav.Controls.Clear();
            _tabs.Clear();

            AddTab("Search books", searchView);
            if (_account == null)
            {
                AddTab("Staff login", loginView);
            }
            else
            {
                AddTab("Register client", registerView);
                AddTab("Circulation", circView);
                if (_account.IsAdmin) AddTab("Admin", adminView);
            }
        }

        private void AddTab(string text, Control view)
        {
            var b = new RButton(text, BtnKind.Nav) { Margin = new Padding(0, 0, 6, 0), MinimumSize = new Size(100, 42) };
            b.Click += delegate { ShowView(view); };
            nav.Controls.Add(b);
            _tabs.Add(new KeyValuePair<RButton, Control>(b, view));
        }

        private void ShowView(Control view)
        {
            _active = view;
            foreach (Control c in content.Controls) c.Visible = (c == view);
            foreach (var t in _tabs) t.Key.Active = (t.Value == view);
        }

        // ---------- Login / logout ----------
        private void OnLoggedIn(Account account)
        {
            _account = account;
            circView.AccountId = account.Id;
            userAvatar.Initial = account.Username;
            lblUser.Text = account.Username + "   ·   " + (account.IsAdmin ? "Admin" : "Librarian");
            userPanel.Visible = true;
            RebuildNav();
            ShowView(circView);
        }

        private void Logout()
        {
            _account = null;
            circView.AccountId = 0;
            circView.Reset();
            loginView.Reset();
            userPanel.Visible = false;
            RebuildNav();
            ShowView(loginView);
        }
    }

    // Placeholder for the admin features (add books/copies, manage accounts, reports)
    public class AdminHomeView : UserControl
    {
        public AdminHomeView()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            Font = Theme.Base;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, Padding = new Padding(32, 28, 32, 28) };
            var card = new Card { Dock = DockStyle.Top, Height = 170, Padding = new Padding(32) };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(Theme.HeadingLabel("Admin tools"), 0, 0);
            t.Controls.Add(Theme.MutedLabel("Coming next: add books and copies, manage accounts, generate reports."), 0, 1);
            card.Controls.Add(t);
            root.Controls.Add(card, 0, 0);
            Controls.Add(root);
        }
    }
}