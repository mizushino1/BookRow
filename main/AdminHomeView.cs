using System;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    public class AdminHomeView : UserControl
    {
        private readonly ClientService _clients = new ClientService();

        private InputBox txtAccountSearch;
        private SelectBox cboAccountRole;
        private DataGridView gridAccounts;
        private Label lblAccountCount;

        private InputBox txtClientSearch;
        private SelectBox cboClientStatus;
        private DataGridView gridClients;
        private Label lblClientCount;

        public AdminHomeView()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            Font = Theme.Base;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(32, 24, 32, 28) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var titles = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = new Padding(0, 0, 0, 16) };
            titles.Controls.Add(new Label { Text = "Admin tools", Font = Theme.Title, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0) });
            titles.Controls.Add(new Label { Text = "Manage staff accounts and registered clients.", Font = Theme.Base, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(2, 2, 0, 0) });
            root.Controls.Add(titles, 0, 0);

            var tabs = new TabControl { Dock = DockStyle.Fill, Font = Theme.Semibold };

            var tabAccounts = new TabPage("Accounts") { BackColor = Theme.Bg, Padding = new Padding(16) };
            tabAccounts.Controls.Add(BuildAccountsSection());

            var tabClients = new TabPage("Registered clients") { BackColor = Theme.Bg, Padding = new Padding(16) };
            tabClients.Controls.Add(BuildClientsSection());

            tabs.TabPages.Add(tabAccounts);
            tabs.TabPages.Add(tabClients);
            root.Controls.Add(tabs, 0, 1);

            Controls.Add(root);

            Load += delegate
            {
                cboAccountRole.SelectedIndex = 0;
                cboClientStatus.SelectedIndex = 0;
                RunAccountsSearch();
                RunClientsSearch();
            };
        }

        private Control BuildAccountsSection()
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var f = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 12) };
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            txtAccountSearch = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            txtAccountSearch.SetPlaceholder("Search by username...");
            txtAccountSearch.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { RunAccountsSearch(); e.SuppressKeyPress = true; } };

            cboAccountRole = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(10, 0, 0, 0), Placeholder = "All roles" };
            cboAccountRole.Items.AddRange(new object[] { "All roles", "admin", "librarian" });
            cboAccountRole.SelectedIndexChanged += delegate { RunAccountsSearch(); };

            var btnAccSearch = new RButton("Search", BtnKind.Secondary) { Anchor = AnchorStyles.Left, Margin = new Padding(10, 0, 0, 0), MinimumSize = new Size(90, 42) };
            btnAccSearch.Click += delegate { RunAccountsSearch(); };

            lblAccountCount = new Label { Font = Theme.Semibold, ForeColor = Theme.Primary, BackColor = Theme.PrimarySoft, Padding = new Padding(12, 5, 12, 5), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(10, 10, 0, 0) };

            f.Controls.Add(txtAccountSearch, 0, 0);
            f.Controls.Add(cboAccountRole, 1, 0);
            f.Controls.Add(btnAccSearch, 2, 0);
            f.Controls.Add(lblAccountCount, 3, 0);

            gridAccounts = new DataGridView { Dock = DockStyle.Fill };
            Theme.StyleGrid(gridAccounts);
            gridAccounts.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || gridAccounts.Columns[e.ColumnIndex].Name != "Role" || e.Value == null) return;
                e.CellStyle.ForeColor = e.Value.ToString() == "admin" ? Theme.Primary : Theme.Muted;
                e.CellStyle.Font = Theme.Semibold;
            };

            t.Controls.Add(f, 0, 0);
            t.Controls.Add(gridAccounts, 0, 1);
            return t;
        }

        private Control BuildClientsSection()
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var f = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 12) };
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            txtClientSearch = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            txtClientSearch.SetPlaceholder("Search by name, code or email...");
            txtClientSearch.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { RunClientsSearch(); e.SuppressKeyPress = true; } };

            cboClientStatus = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(10, 0, 0, 0), Placeholder = "All statuses" };
            cboClientStatus.Items.AddRange(new object[] { "All statuses", "active", "expired", "suspended" });
            cboClientStatus.SelectedIndexChanged += delegate { RunClientsSearch(); };

            var btnCliSearch = new RButton("Search", BtnKind.Secondary) { Anchor = AnchorStyles.Left, Margin = new Padding(10, 0, 0, 0), MinimumSize = new Size(90, 42) };
            btnCliSearch.Click += delegate { RunClientsSearch(); };

            lblClientCount = new Label { Font = Theme.Semibold, ForeColor = Theme.Primary, BackColor = Theme.PrimarySoft, Padding = new Padding(12, 5, 12, 5), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(10, 10, 0, 0) };

            f.Controls.Add(txtClientSearch, 0, 0);
            f.Controls.Add(cboClientStatus, 1, 0);
            f.Controls.Add(btnCliSearch, 2, 0);
            f.Controls.Add(lblClientCount, 3, 0);

            gridClients = new DataGridView { Dock = DockStyle.Fill };
            Theme.StyleGrid(gridClients);
            gridClients.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || gridClients.Columns[e.ColumnIndex].Name != "Status" || e.Value == null) return;
                string v = e.Value.ToString();
                e.CellStyle.ForeColor = v == "active" ? Theme.Success : Theme.Danger;
                e.CellStyle.Font = Theme.Semibold;
            };

            t.Controls.Add(f, 0, 0);
            t.Controls.Add(gridClients, 0, 1);
            return t;
        }

        private void RunAccountsSearch()
        {
            try
            {
                string role = cboAccountRole.SelectedIndex > 0 ? cboAccountRole.SelectedItem.ToString() : null;
                var dt = AuthService.SearchAccounts(txtAccountSearch.Text, role);
                gridAccounts.DataSource = dt;
                lblAccountCount.Text = dt.Rows.Count + (dt.Rows.Count == 1 ? " account" : " accounts");
            }
            catch (Exception ex) { MessageBox.Show("Could not load accounts: " + ex.Message, "BookRow"); }
        }

        private void RunClientsSearch()
        {
            try
            {
                string status = cboClientStatus.SelectedIndex > 0 ? cboClientStatus.SelectedItem.ToString() : null;
                var dt = _clients.SearchClients(txtClientSearch.Text, status);
                gridClients.DataSource = dt;
                lblClientCount.Text = dt.Rows.Count + (dt.Rows.Count == 1 ? " client" : " clients");
            }
            catch (Exception ex) { MessageBox.Show("Could not load clients: " + ex.Message, "BookRow"); }
        }
    }
}