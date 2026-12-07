using System;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    // Admin: full CRUD for staff accounts and registered clients.
    public class AdminHomeView : UserControl
    {
        // Set by Form1 after login so an admin can't delete or demote their own account.
        public int CurrentAccountId { get; set; }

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
            titles.Controls.Add(new Label { Text = "Add, edit and remove staff accounts and registered clients. Click a header to sort, double-click a row to edit.", Font = Theme.Base, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(2, 2, 0, 0) });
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

        // ------------------------------------------------------------ Accounts
        private Control BuildAccountsSection()
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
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

            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 12) };
            var btnAdd = new RButton("+ Add account", BtnKind.Primary) { MinimumSize = new Size(140, 42), Margin = new Padding(0, 0, 8, 0) };
            var btnEdit = new RButton("Edit", BtnKind.Secondary) { MinimumSize = new Size(90, 42), Margin = new Padding(0, 0, 8, 0) };
            var btnDel = new RButton("Delete", BtnKind.Secondary) { MinimumSize = new Size(90, 42), Margin = new Padding(0) };
            btnAdd.Click += delegate { AddAccount(); };
            btnEdit.Click += delegate { EditAccount(); };
            btnDel.Click += delegate { DeleteAccount(); };
            actions.Controls.Add(btnAdd);
            actions.Controls.Add(btnEdit);
            actions.Controls.Add(btnDel);

            gridAccounts = new DataGridView { Dock = DockStyle.Fill };
            Theme.StyleGrid(gridAccounts);
            gridAccounts.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || gridAccounts.Columns[e.ColumnIndex].Name != "Role" || e.Value == null) return;
                e.CellStyle.ForeColor = e.Value.ToString() == "admin" ? Theme.Primary : Theme.Muted;
                e.CellStyle.Font = Theme.Semibold;
            };
            gridAccounts.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) EditAccount(); };

            t.Controls.Add(f, 0, 0);
            t.Controls.Add(actions, 0, 1);
            t.Controls.Add(gridAccounts, 0, 2);
            return t;
        }

        private Account SelectedAccount()
        {
            if (gridAccounts.SelectedRows.Count == 0) return null;
            var row = gridAccounts.SelectedRows[0];
            return new Account
            {
                Id = Convert.ToInt32(row.Cells["ID"].Value),
                Username = Convert.ToString(row.Cells["Username"].Value),
                Role = Convert.ToString(row.Cells["Role"].Value)
            };
        }

        private void AddAccount()
        {
            using (var f = new AccountEditForm(null, CurrentAccountId))
                if (f.ShowDialog(FindForm()) == DialogResult.OK) RunAccountsSearch();
        }

        private void EditAccount()
        {
            var a = SelectedAccount();
            if (a == null) { MessageBox.Show("Select an account first.", "BookRow"); return; }
            using (var f = new AccountEditForm(a, CurrentAccountId))
                if (f.ShowDialog(FindForm()) == DialogResult.OK) RunAccountsSearch();
        }

        private void DeleteAccount()
        {
            var a = SelectedAccount();
            if (a == null) { MessageBox.Show("Select an account first.", "BookRow"); return; }
            if (a.Id == CurrentAccountId)
            { MessageBox.Show("You can't delete the account you are signed in with.", "BookRow"); return; }

            if (MessageBox.Show("Delete the account \"" + a.Username + "\" (" + a.Role + ")?\n\nThis can't be undone.",
                    "Delete account", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                AuthService.DeleteAccount(a.Id, CurrentAccountId);
                RunAccountsSearch();
            }
            catch (InvalidOperationException ex) { MessageBox.Show(ex.Message, "Cannot delete"); }
            catch (Exception ex) { MessageBox.Show("Delete failed: " + ex.Message, "BookRow"); }
        }

        // ------------------------------------------------------------ Clients
        private Control BuildClientsSection()
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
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

            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 12) };
            var btnAdd = new RButton("+ Add client", BtnKind.Primary) { MinimumSize = new Size(130, 42), Margin = new Padding(0, 0, 8, 0) };
            var btnEdit = new RButton("Edit", BtnKind.Secondary) { MinimumSize = new Size(90, 42), Margin = new Padding(0, 0, 8, 0) };
            var btnRenew = new RButton("Renew +" + ClientService.SubscriptionMonths + " months", BtnKind.Secondary) { MinimumSize = new Size(150, 42), Margin = new Padding(0, 0, 8, 0) };
            var btnDel = new RButton("Delete", BtnKind.Secondary) { MinimumSize = new Size(90, 42), Margin = new Padding(0) };
            btnAdd.Click += delegate { AddClient(); };
            btnEdit.Click += delegate { EditClient(); };
            btnRenew.Click += delegate { RenewClient(); };
            btnDel.Click += delegate { DeleteClient(); };
            actions.Controls.Add(btnAdd);
            actions.Controls.Add(btnEdit);
            actions.Controls.Add(btnRenew);
            actions.Controls.Add(btnDel);

            gridClients = new DataGridView { Dock = DockStyle.Fill };
            Theme.StyleGrid(gridClients);
            gridClients.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || gridClients.Columns[e.ColumnIndex].Name != "Status" || e.Value == null) return;
                string v = e.Value.ToString();
                e.CellStyle.ForeColor = v == "active" ? Theme.Success : Theme.Danger;
                e.CellStyle.Font = Theme.Semibold;
            };
            gridClients.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) EditClient(); };

            t.Controls.Add(f, 0, 0);
            t.Controls.Add(actions, 0, 1);
            t.Controls.Add(gridClients, 0, 2);
            return t;
        }

        private string SelectedClientCode()
        {
            if (gridClients.SelectedRows.Count == 0) return null;
            return Convert.ToString(gridClients.SelectedRows[0].Cells["Code"].Value);
        }

        private void AddClient()
        {
            using (var f = new ClientEditForm(null))
                if (f.ShowDialog(FindForm()) == DialogResult.OK) RunClientsSearch();
        }

        private void EditClient()
        {
            string code = SelectedClientCode();
            if (code == null) { MessageBox.Show("Select a client first.", "BookRow"); return; }
            try
            {
                var c = _clients.FindByCode(code);
                if (c == null) { MessageBox.Show("That client no longer exists.", "BookRow"); RunClientsSearch(); return; }
                using (var f = new ClientEditForm(c))
                    if (f.ShowDialog(FindForm()) == DialogResult.OK) RunClientsSearch();
            }
            catch (Exception ex) { MessageBox.Show("Could not load the client: " + ex.Message, "BookRow"); }
        }

        private void RenewClient()
        {
            string code = SelectedClientCode();
            if (code == null) { MessageBox.Show("Select a client first.", "BookRow"); return; }
            if (MessageBox.Show("Extend " + code + "'s subscription by " + ClientService.SubscriptionMonths + " months?",
                    "Renew subscription", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                var until = _clients.Renew(code);
                RunClientsSearch();
                MessageBox.Show("Subscription is now valid until " + until.ToString("MMM dd, yyyy") + ".", "BookRow");
            }
            catch (InvalidOperationException ex) { MessageBox.Show(ex.Message, "BookRow"); }
            catch (Exception ex) { MessageBox.Show("Renew failed: " + ex.Message, "BookRow"); }
        }

        private void DeleteClient()
        {
            string code = SelectedClientCode();
            if (code == null) { MessageBox.Show("Select a client first.", "BookRow"); return; }
            string name = gridClients.SelectedRows[0].Cells["First name"].Value + " " + gridClients.SelectedRows[0].Cells["Last name"].Value;
            if (MessageBox.Show("Delete " + name + " (" + code + ")?\n\nThis can't be undone.",
                    "Delete client", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                _clients.Delete(code);
                RunClientsSearch();
            }
            catch (InvalidOperationException ex) { MessageBox.Show(ex.Message, "Cannot delete"); }
            catch (Exception ex) { MessageBox.Show("Delete failed: " + ex.Message, "BookRow"); }
        }

        // ------------------------------------------------------------ Loading
        private void RunAccountsSearch()
        {
            try
            {
                string role = cboAccountRole.SelectedIndex > 0 ? cboAccountRole.SelectedItem.ToString() : null;
                var dt = AuthService.SearchAccounts(txtAccountSearch.Text, role);
                Bind(gridAccounts, dt);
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
                Bind(gridClients, dt);
                lblClientCount.Text = dt.Rows.Count + (dt.Rows.Count == 1 ? " client" : " clients");
            }
            catch (Exception ex) { MessageBox.Show("Could not load clients: " + ex.Message, "BookRow"); }
        }

        // Rebinds a grid but keeps its sort order and column format.
        private static void Bind(DataGridView g, System.Data.DataTable dt)
        {
            string sortName = g.SortedColumn != null ? g.SortedColumn.Name : null;
            SortOrder order = g.SortOrder;

            g.DataSource = dt;
            foreach (DataGridViewColumn c in g.Columns) c.SortMode = DataGridViewColumnSortMode.Automatic;
            foreach (var name in new[] { "Subscribed", "Expires", "Birthdate" })
                if (g.Columns.Contains(name)) g.Columns[name].DefaultCellStyle.Format = "MMM dd, yyyy";

            if (sortName != null && order != SortOrder.None && g.Columns.Contains(sortName))
                g.Sort(g.Columns[sortName], order == SortOrder.Descending
                    ? System.ComponentModel.ListSortDirection.Descending
                    : System.ComponentModel.ListSortDirection.Ascending);
        }
    }
}