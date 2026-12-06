using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    // Everything the details modal needs about one title.
    public class BookDetails
    {
        public Book Book;
        public string Authors;
        public string Genres;
        public DataTable Copies;   // Barcode, Shelf, Status, Due back
        public int Total;
        public int Available;
    }

    // Opens when a row in "Search books" is double-clicked. Admins also get edit / delete buttons.
    public class BookDetailsForm : Form
    {
        private readonly BookService _books = new BookService();
        private readonly bool _admin;
        private readonly bool _staff;   // librarian or admin: may view / print copy barcodes
        private BookDetails _d;
        private DataGridView _grid;

        // True when an admin changed or deleted something, so the search list should refresh.
        public bool Changed { get; private set; }

        public BookDetailsForm(BookDetails d, bool isAdmin) : this(d, isAdmin, isAdmin) { }

        public BookDetailsForm(BookDetails d, bool isAdmin, bool isStaff)
        {
            _d = d;
            _admin = isAdmin;
            _staff = isStaff || isAdmin;

            Text = "Book details";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(900, 740);
            MinimumSize = new Size(780, 620);
            ShowInTaskbar = false;
            MinimizeBox = false;
            BackColor = Theme.Bg;
            Font = Theme.Base;

            Render();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // (Re)builds the whole window from _d.
        private void Render()
        {
            SuspendLayout();
            var old = new List<Control>();
            foreach (Control c in Controls) old.Add(c);
            Controls.Clear();
            foreach (var c in old) c.Dispose();

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(28, 24, 28, 20) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // title
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // info card
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));  // copies
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 60F));  // footer

            root.Controls.Add(BuildHeader(_d), 0, 0);
            root.Controls.Add(BuildInfo(_d), 0, 1);
            root.Controls.Add(BuildCopies(_d), 0, 2);

            var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 12, 0, 0) };
            var btnClose = new RButton("Close", BtnKind.Primary) { MinimumSize = new Size(110, 44), Margin = new Padding(0, 0, 10, 0) };
            btnClose.Click += delegate { Close(); };
            footer.Controls.Add(btnClose);
            if (_admin)
            {
                var btnDelete = new RButton("Delete book", BtnKind.Secondary) { MinimumSize = new Size(130, 44), Margin = new Padding(0, 0, 10, 0) };
                btnDelete.Click += delegate { DeleteBook(); };
                var btnEdit = new RButton("Edit book", BtnKind.Secondary) { MinimumSize = new Size(120, 44), Margin = new Padding(0, 0, 10, 0) };
                btnEdit.Click += delegate { EditBook(); };
                footer.Controls.Add(btnDelete);
                footer.Controls.Add(btnEdit);
            }
            root.Controls.Add(footer, 0, 3);

            Controls.Add(root);
            ResumeLayout(true);
        }

        private void Reload(string code = null)
        {
            try
            {
                var nd = _books.GetDetails(code ?? _d.Book.Code);
                if (nd == null) { Close(); return; }
                _d = nd;
                Render();
            }
            catch (Exception ex) { MessageBox.Show("Could not refresh: " + ex.Message, "BookRow"); }
        }

        // ---------------------------------------------------------- admin actions
        private void EditBook()
        {
            using (var f = new BookEditForm(_d))
                if (f.ShowDialog(this) == DialogResult.OK) { Changed = true; Reload(f.NewCode); }
        }

        private void DeleteBook()
        {
            string msg = "Delete \"" + _d.Book.Title + "\" (" + _d.Book.Code + ")" +
                         (_d.Total > 0 ? " and its " + _d.Total + (_d.Total == 1 ? " copy" : " copies") : "") + "?\n\nThis can't be undone.";
            if (MessageBox.Show(this, msg, "Delete book", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                _books.DeleteBook(_d.Book.Code);
                Changed = true;
                Close();
            }
            catch (InvalidOperationException ex) { MessageBox.Show(this, ex.Message, "Cannot delete"); }
            catch (Exception ex) { MessageBox.Show(this, "Delete failed: " + ex.Message, "BookRow"); }
        }

        private bool SelectedCopy(out string barcode, out string shelf, out string status)
        {
            barcode = shelf = status = null;
            if (_grid == null || _grid.SelectedRows.Count == 0) return false;
            var row = _grid.SelectedRows[0];
            barcode = Convert.ToString(row.Cells["Barcode"].Value);
            shelf = Convert.ToString(row.Cells["Shelf"].Value);
            status = Convert.ToString(row.Cells["Status"].Value);
            return true;
        }

        private void AddCopy()
        {
            string shelf = null;
            if (_d.Copies.Rows.Count > 0) shelf = Convert.ToString(_d.Copies.Rows[0]["Shelf"]);   // same shelf as the others by default
            using (var f = new CopyEditForm(_d.Book.Code, null, shelf, null))
                if (f.ShowDialog(this) == DialogResult.OK) { Changed = true; Reload(); }
        }

        private void EditCopy()
        {
            string barcode, shelf, status;
            if (!SelectedCopy(out barcode, out shelf, out status)) { MessageBox.Show(this, "Select a copy first.", "BookRow"); return; }
            using (var f = new CopyEditForm(_d.Book.Code, barcode, shelf, status))
                if (f.ShowDialog(this) == DialogResult.OK) { Changed = true; Reload(); }
        }

        private void DeleteCopy()
        {
            string barcode, shelf, status;
            if (!SelectedCopy(out barcode, out shelf, out status)) { MessageBox.Show(this, "Select a copy first.", "BookRow"); return; }
            if (MessageBox.Show(this, "Delete the copy with barcode " + barcode + "?\n\nThis can't be undone.", "Delete copy",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                _books.DeleteCopy(barcode);
                Changed = true;
                Reload();
            }
            catch (InvalidOperationException ex) { MessageBox.Show(this, ex.Message, "Cannot delete"); }
            catch (Exception ex) { MessageBox.Show(this, "Delete failed: " + ex.Message, "BookRow"); }
        }

        // Opens the barcode label window (with its Print button) for one copy.
        private void ShowBarcodeLabel(string barcode)
        {
            if (string.IsNullOrWhiteSpace(barcode)) return;
            try
            {
                using (var f = new BarcodeLabelForm(_d.Book.Title, new List<string> { barcode.Trim() }))
                    f.ShowDialog(this);
            }
            catch (Exception ex) { MessageBox.Show(this, "Could not show the barcode: " + ex.Message, "BookRow"); }
        }

        // ---------------------------------------------------------- layout
        private static string Show(string s) { return string.IsNullOrWhiteSpace(s) ? "—" : s; }

        private Control BuildHeader(BookDetails d)
        {
            var t = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 14) };
            t.Controls.Add(new Label { Text = d.Book.Title, Font = Theme.Title, ForeColor = Theme.Text, AutoSize = true, MaximumSize = new Size(820, 0), Margin = new Padding(0) });
            if (!string.IsNullOrWhiteSpace(d.Book.Subtitle))
                t.Controls.Add(new Label { Text = d.Book.Subtitle, Font = Theme.Heading, ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(820, 0), Margin = new Padding(2, 2, 0, 0) });

            bool any = d.Available > 0;
            string text = d.Total == 0 ? "No copies registered"
                        : d.Available + " of " + d.Total + (d.Total == 1 ? " copy" : " copies") + " available";
            t.Controls.Add(new Label
            {
                Text = text,
                Font = Theme.Semibold,
                AutoSize = true,
                Padding = new Padding(12, 5, 12, 5),
                ForeColor = any ? Theme.Success : Theme.Danger,
                BackColor = any ? Theme.SuccessSoft : Theme.DangerSoft,
                Margin = new Padding(0, 12, 0, 0)
            });
            return t;
        }

        private Control BuildInfo(BookDetails d)
        {
            var card = new Card { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 0, 0, 16), Padding = new Padding(26, 20, 26, 14) };
            var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 4, Location = new Point(26, 20) };
            for (int i = 0; i < 4; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            int row = 0;
            Pair(t, row, 0, "Book code", d.Book.Code); Pair(t, row++, 2, "Language", d.Book.Language);
            Pair(t, row, 0, "Publisher", d.Book.Publisher); Pair(t, row++, 2, "Published year", d.Book.PublishedYear.HasValue ? d.Book.PublishedYear.Value.ToString() : null);
            Pair(t, row, 0, "Edition", d.Book.Edition); row++;
            Wide(t, row++, "Authors", d.Authors);
            Wide(t, row++, "Genres", d.Genres);
            t.RowCount = row;
            for (int i = 0; i < row; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            card.Controls.Add(t);
            return card;
        }

        private static Label Cap(string text)
        {
            return new Label { Text = text, Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(0, 6, 18, 6) };
        }

        private static Label Val(string text, int maxWidth)
        {
            return new Label { Text = Show(text), Font = Theme.Semibold, ForeColor = Theme.Text, AutoSize = true, MaximumSize = new Size(maxWidth, 0), Margin = new Padding(0, 5, 36, 6) };
        }

        private static void Pair(TableLayoutPanel t, int row, int col, string caption, string value)
        {
            t.Controls.Add(Cap(caption), col, row);
            t.Controls.Add(Val(value, 260), col + 1, row);
        }

        private static void Wide(TableLayoutPanel t, int row, string caption, string value)
        {
            t.Controls.Add(Cap(caption), 0, row);
            var v = Val(value, 660);
            t.Controls.Add(v, 1, row);
            t.SetColumnSpan(v, 3);
        }

        private Control BuildCopies(BookDetails d)
        {
            var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(22, 18, 22, 14) };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            t.Controls.Add(Theme.HeadingLabel("Copies"), 0, 0);
            string note = "Each copy has its own barcode and status.";
            if (_admin) note += " Double-click a copy to edit it.";
            if (_staff) note += " Use \"View / print\" to open its barcode label.";
            t.Controls.Add(Theme.MutedLabel(note), 0, 1);

            if (_admin)
            {
                var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
                var btnAdd = new RButton("+ Add copy", BtnKind.Primary) { MinimumSize = new Size(120, 40), Margin = new Padding(0, 0, 8, 0) };
                var btnEdit = new RButton("Edit copy", BtnKind.Secondary) { MinimumSize = new Size(110, 40), Margin = new Padding(0, 0, 8, 0) };
                var btnDel = new RButton("Delete copy", BtnKind.Secondary) { MinimumSize = new Size(120, 40), Margin = new Padding(0) };
                btnAdd.Click += delegate { AddCopy(); };
                btnEdit.Click += delegate { EditCopy(); };
                btnDel.Click += delegate { DeleteCopy(); };
                actions.Controls.Add(btnAdd);
                actions.Controls.Add(btnEdit);
                actions.Controls.Add(btnDel);
                t.Controls.Add(actions, 0, 2);
            }

            _grid = null;
            if (d.Total == 0)
            {
                t.Controls.Add(new Label
                {
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = Theme.Muted,
                    Font = Theme.Heading,
                    Text = "No copies have been registered for this title yet."
                }, 0, 3);
            }
            else
            {
                var grid = new DataGridView { Dock = DockStyle.Fill };
                Theme.StyleGrid(grid);
                grid.DataSource = d.Copies;
                foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.Automatic;
                if (grid.Columns.Contains("Due back")) grid.Columns["Due back"].DefaultCellStyle.Format = "MMM dd, yyyy";

                grid.CellFormatting += (s, e) =>
                {
                    if (e.RowIndex < 0 || grid.Columns[e.ColumnIndex].Name != "Status" || e.Value == null) return;
                    string v = e.Value.ToString();
                    e.CellStyle.ForeColor = v == "available" ? Theme.Success : (v == "borrowed" ? Theme.Danger : Theme.Muted);
                    e.CellStyle.Font = Theme.Semibold;
                };
                if (_staff)
                {
                    // One button per copy, only for logged-in staff: opens that copy's barcode label (view + print).
                    var btnCol = new DataGridViewButtonColumn
                    {
                        Name = "BarcodeLabel",
                        HeaderText = "Barcode label",
                        Text = "View / print",
                        UseColumnTextForButtonValue = true,
                        FlatStyle = FlatStyle.Flat,
                        SortMode = DataGridViewColumnSortMode.NotSortable,
                        Width = 140
                    };
                    btnCol.DefaultCellStyle.ForeColor = Theme.Primary;
                    btnCol.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    grid.Columns.Add(btnCol);
                    grid.CellClick += (s, e) =>
                    {
                        if (e.RowIndex < 0 || grid.Columns[e.ColumnIndex].Name != "BarcodeLabel") return;
                        ShowBarcodeLabel(Convert.ToString(grid.Rows[e.RowIndex].Cells["Barcode"].Value));
                    };
                }
                if (_admin) grid.CellDoubleClick += (s, e) =>
                {
                    if (e.RowIndex >= 0 && grid.Columns[e.ColumnIndex].Name != "BarcodeLabel") EditCopy();
                };

                _grid = grid;
                t.Controls.Add(grid, 0, 3);
            }

            card.Controls.Add(t);
            return card;
        }
    }
}