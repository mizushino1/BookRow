using System;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    // Starter UI built in code so it works with your existing Form1.Designer.cs unchanged.
    // Later you can split each tab into its own UserControl.
    public partial class Form1 : Form
    {
        private readonly BookService _books = new BookService();
        private readonly ClientService _clients = new ClientService();
        private readonly CirculationController _circ = new CirculationController();

        // TODO: replace with the logged-in account (Login use case)
        private int _currentAccountId = 1;

        // Search tab
        private TextBox txtKeyword; private ComboBox cboGenre, cboLanguage; private NumericUpDown nudYear;
        private CheckBox chkYear, chkAvailable; private DataGridView gridBooks;

        // Register tab
        private TextBox txtFirst, txtLast, txtContact, txtEmail; private ComboBox cboGender;

        // Circulation tab
        private TextBox txtClientCode, txtBarcode; private Label lblBorrower; private ListBox lstLog;
        private Client _currentClient;

        public Form1()
        {
            InitializeComponent();
            Text = "BookRow";
            BuildUi();
            Load += Form1_Load;
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            try
            {
                cboGenre.Items.Add(new ComboItem("", "All genres"));
                foreach (var g in _books.GetGenres()) cboGenre.Items.Add(new ComboItem(g.Key, g.Value));
                cboGenre.SelectedIndex = 0;

                cboLanguage.Items.Add("All languages");
                foreach (var l in _books.GetLanguages()) cboLanguage.Items.Add(l);
                cboLanguage.SelectedIndex = 0;

                RunSearch();
            }
            catch (Exception ex) { MessageBox.Show("Database error: " + ex.Message); }
        }

        private class ComboItem
        {
            public string Code; public string Name;
            public ComboItem(string c, string n) { Code = c; Name = n; }
            public override string ToString() { return Name; }
        }

        // ---------- UI ----------
        private void BuildUi()
        {
            var tabs = new TabControl { Dock = DockStyle.Fill };
            var tSearch = new TabPage("Search Books");
            var tRegister = new TabPage("Register Client");
            var tCirc = new TabPage("Circulation");
            tabs.TabPages.AddRange(new[] { tSearch, tRegister, tCirc });
            Controls.Add(tabs);

            // --- Search ---
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(6) };
            txtKeyword = new TextBox { Width = 240 };
            cboGenre = new ComboBox { Width = 140, DropDownStyle = ComboBoxStyle.DropDownList };
            cboLanguage = new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList };
            chkYear = new CheckBox { Text = "Year", AutoSize = true };
            nudYear = new NumericUpDown { Minimum = 1000, Maximum = 2100, Value = DateTime.Today.Year, Width = 70 };
            chkAvailable = new CheckBox { Text = "Available only", AutoSize = true };
            var btnSearch = new Button { Text = "Search", AutoSize = true };
            btnSearch.Click += delegate { RunSearch(); };
            txtKeyword.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { RunSearch(); e.SuppressKeyPress = true; } };
            top.Controls.AddRange(new Control[] { new Label { Text = "Keyword:", AutoSize = true, Padding = new Padding(0, 6, 0, 0) },
                txtKeyword, cboGenre, cboLanguage, chkYear, nudYear, chkAvailable, btnSearch });
            gridBooks = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells
            };
            tSearch.Controls.Add(gridBooks);
            tSearch.Controls.Add(top);

            // --- Register ---
            var reg = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(12) };
            txtFirst = new TextBox { Width = 250 }; txtLast = new TextBox { Width = 250 };
            cboGender = new ComboBox { Width = 250, DropDownStyle = ComboBoxStyle.DropDownList };
            cboGender.Items.AddRange(new object[] { "Male", "Female", "Other" });
            txtContact = new TextBox { Width = 250 }; txtEmail = new TextBox { Width = 250 };
            AddRow(reg, "First name", txtFirst); AddRow(reg, "Last name", txtLast); AddRow(reg, "Gender", cboGender);
            AddRow(reg, "Contact number", txtContact); AddRow(reg, "Email", txtEmail);
            var btnReg = new Button { Text = "Register subscriber", AutoSize = true };
            btnReg.Click += BtnRegister_Click;
            reg.Controls.Add(new Label()); reg.Controls.Add(btnReg);
            tRegister.Controls.Add(reg);

            // --- Circulation ---
            var circ = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(12) };
            txtClientCode = new TextBox { Width = 200 };
            var btnVal = new Button { Text = "Validate borrower", AutoSize = true };
            btnVal.Click += BtnValidate_Click;
            circ.Controls.Add(new Label { Text = "Client ID / code", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });
            circ.Controls.Add(txtClientCode); circ.Controls.Add(btnVal);
            lblBorrower = new Label { AutoSize = true, Text = "No borrower validated." };
            circ.Controls.Add(new Label()); circ.Controls.Add(lblBorrower); circ.SetColumnSpan(lblBorrower, 2);
            txtBarcode = new TextBox { Width = 200 };
            var btnOut = new Button { Text = "Checkout", AutoSize = true };
            var btnIn = new Button { Text = "Return", AutoSize = true };
            btnOut.Click += BtnCheckout_Click; btnIn.Click += BtnReturn_Click;
            txtBarcode.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { BtnCheckout_Click(s, e); e.SuppressKeyPress = true; } };
            var btns = new FlowLayoutPanel { AutoSize = true };
            btns.Controls.AddRange(new Control[] { btnOut, btnIn });
            circ.Controls.Add(new Label { Text = "Book barcode (scan)", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });
            circ.Controls.Add(txtBarcode); circ.Controls.Add(btns);
            lstLog = new ListBox { Dock = DockStyle.Fill };
            tCirc.Controls.Add(lstLog);
            tCirc.Controls.Add(circ);
        }

        private static void AddRow(TableLayoutPanel p, string label, Control c)
        {
            p.Controls.Add(new Label { Text = label, AutoSize = true, Padding = new Padding(0, 6, 12, 0) });
            p.Controls.Add(c);
        }

        // ---------- Handlers ----------
        private void RunSearch()
        {
            try
            {
                var genre = cboGenre.SelectedItem as ComboItem;
                var f = new BookSearchFilter
                {
                    Keyword = txtKeyword.Text,
                    GenreCode = genre == null ? null : genre.Code,
                    Language = cboLanguage.SelectedIndex > 0 ? cboLanguage.SelectedItem.ToString() : null,
                    PublishedYear = chkYear.Checked ? (int?)nudYear.Value : null,
                    AvailableOnly = chkAvailable.Checked
                };
                gridBooks.DataSource = _books.Search(f);
            }
            catch (Exception ex) { MessageBox.Show("Search failed: " + ex.Message); }
        }

        private void BtnRegister_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtFirst.Text) || string.IsNullOrWhiteSpace(txtLast.Text))
            { MessageBox.Show("First and last name are required."); return; }
            try
            {
                var code = _clients.Register(new Client
                {
                    FirstName = txtFirst.Text.Trim(),
                    LastName = txtLast.Text.Trim(),
                    Gender = cboGender.SelectedItem as string,
                    ContactNumber = txtContact.Text.Trim(),
                    Email = txtEmail.Text.Trim()
                });
                MessageBox.Show("Registered. Client code: " + code);
                txtClientCode.Text = code;
                txtFirst.Clear(); txtLast.Clear(); txtContact.Clear(); txtEmail.Clear(); cboGender.SelectedIndex = -1;
            }
            catch (Exception ex) { MessageBox.Show("Registration failed: " + ex.Message); }
        }

        private void BtnValidate_Click(object sender, EventArgs e)
        {
            try
            {
                var r = _circ.ValidateBorrower(txtClientCode.Text.Trim(), out _currentClient);
                lblBorrower.Text = r.Message;
                lblBorrower.ForeColor = r.Success ? Color.DarkGreen : Color.Firebrick;
                if (!r.Success) _currentClient = null;
            }
            catch (Exception ex) { MessageBox.Show("Error: " + ex.Message); }
        }

        private void BtnCheckout_Click(object sender, EventArgs e)
        {
            if (_currentClient == null) { MessageBox.Show("Validate the borrower first."); return; }
            try
            {
                var r = _circ.CheckoutBook(_currentClient.ClientCode, txtBarcode.Text.Trim(), _currentAccountId);
                Log(r);
                txtBarcode.Clear(); txtBarcode.Focus();
                if (r.Success) RunSearch();
            }
            catch (Exception ex) { MessageBox.Show("Checkout failed: " + ex.Message); }
        }

        private void BtnReturn_Click(object sender, EventArgs e)
        {
            try
            {
                var r = _circ.ReturnBook(txtBarcode.Text.Trim(), _currentAccountId);
                Log(r);
                if (r.FineAmount > 0) MessageBox.Show("Overdue! Request fine payment: " + r.FineAmount.ToString("N2"));
                txtBarcode.Clear(); txtBarcode.Focus();
                if (r.Success) RunSearch();
            }
            catch (Exception ex) { MessageBox.Show("Return failed: " + ex.Message); }
        }

        private void Log(OperationResult r)
        {
            lstLog.Items.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + (r.Success ? "OK  " : "FAIL ") + r.Message);
        }
    }
}