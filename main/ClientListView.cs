using System;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    public static class ClientInfo
    {
        public static int? AgeOf(DateTime? birthdate)
        {
            if (!birthdate.HasValue) return null;
            DateTime today = DateTime.Today, b = birthdate.Value.Date;
            int age = today.Year - b.Year;
            if (b > today.AddYears(-age)) age--;
            return age < 0 ? (int?)null : age;
        }

        public static string Capitalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        public static string TypeLabel(string type)
        {
            int i = Array.IndexOf(ClientService.Types, type);
            return i >= 0 ? ClientService.TypeLabels[i] : Capitalize(type);
        }
    }

    // Librarian: list of registered clients. Searchable, filterable, sortable; double-click for full details and photo.
    public class ClientListView : UserControl
    {
        public int AccountId { get; set; }

        private readonly ClientService _clients = new ClientService();
        private InputBox txtKeyword;
        private SelectBox cboType, cboGender, cboStatus;
        private DataGridView grid;
        private Label lblCount, lblEmpty;
        private bool _loading;

        private static readonly string[] GenderOptions = { "Male", "Female", "Other", "Prefer not to say" };

        public ClientListView()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            Font = Theme.Base;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(32, 24, 32, 28) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 84F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            // ---- title row ----
            var head = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var titles = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Anchor = AnchorStyles.Left };
            titles.Controls.Add(new Label { Text = "Client list", Font = Theme.Title, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0) });
            titles.Controls.Add(new Label { Text = "Search by name, client code or email, then double-click a client for full details and photo.", Font = Theme.Base, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(2, 2, 0, 0) });
            lblCount = new Label { Text = "", Font = Theme.Semibold, ForeColor = Theme.Primary, BackColor = Theme.PrimarySoft, Padding = new Padding(14, 6, 14, 6), AutoSize = true, Anchor = AnchorStyles.Right };
            head.Controls.Add(titles, 0, 0);
            head.Controls.Add(lblCount, 1, 0);

            // ---- filter card ----
            var filterCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(18, 0, 18, 0), Margin = new Padding(0, 0, 0, 16) };
            var f = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1 };
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            f.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            txtKeyword = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            txtKeyword.SetPlaceholder("Search clients...");
            txtKeyword.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { RunSearch(); e.SuppressKeyPress = true; } };

            cboType = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(10, 0, 0, 0), Placeholder = "All types" };
            cboGender = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(10, 0, 0, 0), Placeholder = "All genders" };
            cboStatus = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(10, 0, 0, 0), Placeholder = "All statuses" };

            cboType.Items.Add("All types");
            foreach (var t in ClientService.TypeLabels) cboType.Items.Add(t);
            cboGender.Items.Add("All genders");
            foreach (var g in GenderOptions) cboGender.Items.Add(g);
            cboStatus.Items.Add("All statuses");
            foreach (var s in ClientService.Statuses) cboStatus.Items.Add(ClientInfo.Capitalize(s));
            cboType.SelectedIndex = 0; cboGender.SelectedIndex = 0; cboStatus.SelectedIndex = 0;

            var btnSearch = new RButton("Search", BtnKind.Primary) { Anchor = AnchorStyles.Left, Margin = new Padding(16, 0, 0, 0), MinimumSize = new Size(110, 46) };
            btnSearch.Click += delegate { RunSearch(); };

            cboType.SelectedIndexChanged += delegate { if (!_loading) RunSearch(); };
            cboGender.SelectedIndexChanged += delegate { if (!_loading) RunSearch(); };
            cboStatus.SelectedIndexChanged += delegate { if (!_loading) RunSearch(); };

            f.Controls.Add(txtKeyword, 0, 0);
            f.Controls.Add(cboType, 1, 0);
            f.Controls.Add(cboGender, 2, 0);
            f.Controls.Add(cboStatus, 3, 0);
            f.Controls.Add(btnSearch, 4, 0);
            filterCard.Controls.Add(f);

            // ---- results card ----
            var gridCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(10) };
            grid = new DataGridView { Dock = DockStyle.Fill };
            Theme.StyleGrid(grid);
            grid.CellFormatting += Grid_CellFormatting;
            // Safety net: never show the default "DataGridView Default Error Dialog".
            grid.DataError += (s, e) => { e.ThrowException = false; };
            grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OpenDetails(e.RowIndex); };
            grid.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && grid.CurrentRow != null)
                {
                    OpenDetails(grid.CurrentRow.Index);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };
            lblEmpty = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Theme.Muted,
                Font = Theme.Heading,
                Text = "No clients match your search.\nTry a different keyword or clear a filter.",
                Visible = false
            };
            gridCard.Controls.Add(lblEmpty);
            gridCard.Controls.Add(grid);

            root.Controls.Add(head, 0, 0);
            root.Controls.Add(filterCard, 0, 1);
            root.Controls.Add(gridCard, 0, 2);
            Controls.Add(root);

            // refresh whenever the tab is opened
            VisibleChanged += delegate { if (Visible) RunSearch(); };
        }

        private void Grid_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0) return;
            string name = grid.Columns[e.ColumnIndex].Name;
            if (name == "No.")
            {
                // Must be a string: the cell is a text box cell, so an int here causes
                // "FormatException: Formatted value of the cell has a wrong type".
                e.Value = (e.RowIndex + 1).ToString();   // running count, stays 1..n after sorting or filtering
                e.FormattingApplied = true;
            }
            else if ((name == "Gender" || name == "Age" || name == "Contact" || name == "Email")
                     && (e.Value == null || e.Value == DBNull.Value || e.Value.ToString().Length == 0))
            {
                e.Value = "-";
                e.FormattingApplied = true;
            }
            else if (name == "Status" && e.Value != null)
            {
                e.CellStyle.ForeColor = e.Value.ToString() == "Active" ? Theme.Success : Theme.Danger;
                e.CellStyle.Font = Theme.Semibold;
            }
        }

        public void RunSearch()
        {
            try
            {
                string status = cboStatus.SelectedIndex > 0 ? ClientService.Statuses[cboStatus.SelectedIndex - 1] : null;
                string typeFilter = cboType.SelectedIndex > 0 ? ClientService.Types[cboType.SelectedIndex - 1] : null;
                string genderFilter = cboGender.SelectedIndex > 0 ? GenderOptions[cboGender.SelectedIndex - 1] : null;

                DataTable src = _clients.SearchClients(txtKeyword.Text, status);

                var dt = new DataTable();
                dt.Columns.Add("Client Code", typeof(string));
                dt.Columns.Add("Full Name", typeof(string));
                dt.Columns.Add("Type", typeof(string));
                dt.Columns.Add("Gender", typeof(string));
                dt.Columns.Add("Age", typeof(int));
                dt.Columns.Add("Birthdate", typeof(DateTime));
                dt.Columns.Add("Contact", typeof(string));
                dt.Columns.Add("Email", typeof(string));
                dt.Columns.Add("Date Subscribed", typeof(DateTime));
                dt.Columns.Add("Expires", typeof(DateTime));
                dt.Columns.Add("Status", typeof(string));

                foreach (DataRow r in src.Rows)
                {
                    string type = Convert.ToString(r["Type"]);
                    string gender = r["Gender"] == DBNull.Value ? "" : Convert.ToString(r["Gender"]);
                    if (typeFilter != null && type != typeFilter) continue;
                    if (genderFilter != null && gender != genderFilter) continue;

                    DateTime? birth = r["Birthdate"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(r["Birthdate"]);
                    int? age = ClientInfo.AgeOf(birth);

                    dt.Rows.Add(
                        Convert.ToString(r["Code"]),
                        Convert.ToString(r["Last name"]) + ", " + Convert.ToString(r["First name"]),
                        ClientInfo.TypeLabel(type),
                        gender,
                        age.HasValue ? (object)age.Value : DBNull.Value,
                        birth.HasValue ? (object)birth.Value.Date : DBNull.Value,
                        r["Contact"] == DBNull.Value ? "" : Convert.ToString(r["Contact"]),
                        r["Email"] == DBNull.Value ? "" : Convert.ToString(r["Email"]),
                        Convert.ToDateTime(r["Subscribed"]),
                        Convert.ToDateTime(r["Expires"]),
                        ClientInfo.Capitalize(Convert.ToString(r["Status"])));
                }

                // keep the current sort when searching again
                string sortName = grid.SortedColumn != null ? grid.SortedColumn.Name : null;
                SortOrder sortOrder = grid.SortOrder;

                grid.DataSource = dt;
                if (!grid.Columns.Contains("No."))
                    grid.Columns.Insert(0, new DataGridViewTextBoxColumn { Name = "No.", HeaderText = "No.", SortMode = DataGridViewColumnSortMode.NotSortable });

                foreach (DataGridViewColumn col in grid.Columns)
                    if (col.Name != "No.") col.SortMode = DataGridViewColumnSortMode.Automatic;

                grid.Columns["No."].FillWeight = 30;
                grid.Columns["Client Code"].FillWeight = 55;
                grid.Columns["Full Name"].FillWeight = 110;
                grid.Columns["Type"].FillWeight = 55;
                grid.Columns["Gender"].FillWeight = 55;
                grid.Columns["Age"].FillWeight = 35;
                grid.Columns["Birthdate"].FillWeight = 70;
                grid.Columns["Birthdate"].DefaultCellStyle.Format = "MMM dd, yyyy";
                grid.Columns["Contact"].FillWeight = 75;
                grid.Columns["Email"].FillWeight = 120;
                grid.Columns["Date Subscribed"].FillWeight = 75;
                grid.Columns["Expires"].FillWeight = 75;
                grid.Columns["Status"].FillWeight = 55;
                grid.Columns["Date Subscribed"].DefaultCellStyle.Format = "MMM dd, yyyy";
                grid.Columns["Expires"].DefaultCellStyle.Format = "MMM dd, yyyy";

                if (sortName != null && sortOrder != SortOrder.None && grid.Columns.Contains(sortName))
                    grid.Sort(grid.Columns[sortName], sortOrder == SortOrder.Descending ? ListSortDirection.Descending : ListSortDirection.Ascending);

                bool empty = dt.Rows.Count == 0;
                grid.Visible = !empty;
                lblEmpty.Visible = empty;
                lblCount.Text = dt.Rows.Count + (dt.Rows.Count == 1 ? " client" : " clients");
            }
            catch (Exception ex) { MessageBox.Show("Could not load clients: " + ex.Message, "BookRow"); }
        }

        private void OpenDetails(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= grid.Rows.Count) return;
            string code = Convert.ToString(grid.Rows[rowIndex].Cells["Client Code"].Value);
            try
            {
                var c = _clients.FindByCode(code);
                if (c == null)
                {
                    MessageBox.Show("That client no longer exists.", "BookRow");
                    RunSearch();
                    return;
                }
                using (var f = new ClientDetailsForm(c, AccountId)) f.ShowDialog(FindForm());
                RunSearch();   // the status, type or expiration may have changed
            }
            catch (Exception ex) { MessageBox.Show("Could not load client details: " + ex.Message, "BookRow"); }
        }
    }

    // Full details of one client, with the photo when one was uploaded.
    // The status and client type can be changed and saved here, the subscription can be renewed
    // (which charges the renewal fee), and the client's library card can be reprinted.
    public class ClientDetailsForm : ModalForm
    {
        private readonly ClientService _clients = new ClientService();
        private readonly Image _photo;
        private Client _c;
        private readonly int _accountId;

        private Label pill, lblExpires;
        private SelectBox cboStatus, cboType;
        private AlertLabel lblMsg;

        public ClientDetailsForm(Client c, int accountId) : base("Client details", 820, 600)
        {
            _c = c;
            _accountId = accountId;
            _photo = ClientPhotos.Load(c.ClientCode);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(32, 28, 32, 24) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            // ---- photo ----
            var photoHost = new Panel { Size = new Size(200, 250), BackColor = Theme.PrimarySoft, Anchor = AnchorStyles.Top | AnchorStyles.Left, Margin = new Padding(0, 0, 24, 0) };
            if (_photo != null)
                photoHost.Controls.Add(new PictureBox { Dock = DockStyle.Fill, Image = _photo, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.PrimarySoft });
            else
                photoHost.Controls.Add(new Label { Dock = DockStyle.Fill, Text = "No photo\non file", TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Muted, Font = Theme.Heading });

            // ---- details ----
            var d = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 18, AutoScroll = true };
            d.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
            d.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 18; i++) d.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var name = new Label { Text = c.FullName, Font = Theme.Title, ForeColor = Theme.Text, AutoSize = true, MaximumSize = new Size(440, 0), Margin = new Padding(0, 0, 0, 6) };
            pill = new Label { Font = Theme.Semibold, Padding = new Padding(12, 5, 12, 5), AutoSize = true, Margin = new Padding(0, 0, 0, 14) };
            d.Controls.Add(name, 0, 0); d.SetColumnSpan(name, 2);
            d.Controls.Add(pill, 0, 1); d.SetColumnSpan(pill, 2);

            int r = 2;
            Row(d, ref r, "Client code", c.ClientCode);
            Row(d, ref r, "Gender", c.Gender);
            int? age = ClientInfo.AgeOf(c.Birthdate);
            Row(d, ref r, "Age", age.HasValue ? age.Value + " years old" : null);
            Row(d, ref r, "Birthdate", c.Birthdate.HasValue ? c.Birthdate.Value.ToString("MMM dd, yyyy") : null);
            Row(d, ref r, "Contact number", c.ContactNumber);
            Row(d, ref r, "Email", c.Email);
            Row(d, ref r, "Date subscribed", c.DateSubscribed.ToString("MMM dd, yyyy"));

            d.Controls.Add(new Label { Text = "Expires", Font = Theme.Base, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, 6, 0, 6) }, 0, r);
            lblExpires = new Label { Text = c.ExpirationDate.ToString("MMM dd, yyyy"), Font = Theme.Semibold, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 6, 0, 6) };
            d.Controls.Add(lblExpires, 1, r); r++;

            // ---- editable: status & client type ----
            d.Controls.Add(new Label { Text = "Status", Font = Theme.Base, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, 6, 0, 6) }, 0, r);
            cboStatus = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 3, 0, 3) };
            foreach (var s in ClientService.Statuses) cboStatus.Items.Add(ClientInfo.Capitalize(s));
            cboStatus.SelectedIndex = Math.Max(0, Array.IndexOf(ClientService.Statuses, c.Status));
            d.Controls.Add(cboStatus, 1, r); r++;

            d.Controls.Add(new Label { Text = "Client type", Font = Theme.Base, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, 6, 0, 6) }, 0, r);
            cboType = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 3, 0, 3) };
            foreach (var t in ClientService.TypeLabels) cboType.Items.Add(t);
            cboType.SelectedIndex = Math.Max(0, Array.IndexOf(ClientService.Types, c.ClientType));
            d.Controls.Add(cboType, 1, r); r++;

            var typeNote = new Label
            {
                Text = "Senior citizens get their discount automatically from the birthdate; choose Student or PWD here for those discounts.",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = true,
                MaximumSize = new Size(360, 0),
                Margin = new Padding(0, 0, 0, 6)
            };
            d.Controls.Add(typeNote, 0, r); d.SetColumnSpan(typeNote, 2); r++;

            lblMsg = new AlertLabel { MaximumSize = new Size(380, 0) };
            d.Controls.Add(lblMsg, 0, r); d.SetColumnSpan(lblMsg, 2); r++;

            var btnSave = new RButton("Save changes", BtnKind.Primary) { MinimumSize = new Size(140, 44), Margin = new Padding(0, 10, 10, 0) };
            btnSave.Click += delegate { SaveChanges(); };
            var btnRenew = new RButton("Renew subscription (₱" + ClientFees.RenewalFee.ToString("0.##") + ")", BtnKind.Secondary) { MinimumSize = new Size(210, 44), Margin = new Padding(0, 10, 10, 0) };
            btnRenew.Click += delegate { Renew(); };
            var btnCard = new RButton("Print ID card", BtnKind.Secondary) { MinimumSize = new Size(140, 44), Margin = new Padding(0, 10, 10, 0) };
            btnCard.Click += delegate { using (var card = new ClientCardForm(_c)) card.ShowDialog(this); };
            var btnClose = new RButton("Close", BtnKind.Ghost) { MinimumSize = new Size(100, 44), Margin = new Padding(0, 10, 0, 0) };
            btnClose.Click += delegate { DialogResult = DialogResult.OK; Close(); };

            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 0) };
            buttons.Controls.Add(btnSave);
            buttons.Controls.Add(btnRenew);
            buttons.Controls.Add(btnCard);
            buttons.Controls.Add(btnClose);
            d.Controls.Add(buttons, 0, r); d.SetColumnSpan(buttons, 2);

            root.Controls.Add(photoHost, 0, 0);
            root.Controls.Add(d, 1, 0);
            Controls.Add(root);

            RefreshPill();
            FormClosed += delegate { if (_photo != null) _photo.Dispose(); };
        }

        private void RefreshPill()
        {
            bool valid = _c.IsSubscriptionValid;
            pill.Text = valid ? "Active subscription" : "Not valid (" + ClientInfo.Capitalize(_c.Status) + ")";
            pill.ForeColor = valid ? Theme.Success : Theme.Danger;
            pill.BackColor = valid ? Theme.SuccessSoft : Theme.DangerSoft;
        }

        private void SaveChanges()
        {
            lblMsg.Clear();
            try
            {
                _c.Status = ClientService.Statuses[cboStatus.SelectedIndex];
                _c.ClientType = ClientService.Types[cboType.SelectedIndex];
                _clients.Update(_c);
                _c = _clients.FindByCode(_c.ClientCode) ?? _c;
                RefreshPill();
                lblMsg.ShowMessage("Saved.", true);
            }
            catch (InvalidOperationException ex) { lblMsg.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblMsg.ShowMessage("Could not save: " + ex.Message, false); }
        }

        private void Renew()
        {
            lblMsg.Clear();
            using (var pay = new FeePaymentForm(_c.ClientCode, _c.FullName, "renewal", _accountId))
            {
                if (pay.ShowDialog(this) != DialogResult.OK || pay.Result == null) return;
                try
                {
                    DateTime newExpiry = _clients.Renew(_c.ClientCode);
                    _c = _clients.FindByCode(_c.ClientCode) ?? _c;
                    lblExpires.Text = newExpiry.ToString("MMM dd, yyyy");
                    cboStatus.SelectedIndex = Math.Max(0, Array.IndexOf(ClientService.Statuses, _c.Status));
                    RefreshPill();
                    using (var receipt = new FeeReceiptForm(pay.Result)) receipt.ShowDialog(this);
                    lblMsg.ShowMessage("Renewed until " + newExpiry.ToString("MMM dd, yyyy") + ".", true);
                }
                catch (InvalidOperationException ex) { lblMsg.ShowMessage("Payment was collected, but the renewal failed: " + ex.Message, false); }
                catch (Exception ex) { lblMsg.ShowMessage("Payment was collected, but the renewal failed: " + ex.Message, false); }
            }
        }

        private static void Row(TableLayoutPanel d, ref int r, string caption, string value)
        {
            d.Controls.Add(new Label { Text = caption, Font = Theme.Base, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, 6, 0, 6) }, 0, r);
            d.Controls.Add(new Label { Text = string.IsNullOrWhiteSpace(value) ? "-" : value, Font = Theme.Semibold, ForeColor = Theme.Text, AutoSize = true, MaximumSize = new Size(290, 0), Margin = new Padding(0, 6, 0, 6) }, 1, r);
            r++;
        }
    }
}