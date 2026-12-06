using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    // Public search page (borrowers, librarians and admins all use this)
    public class SearchView : UserControl
    {
        // Set by Form1: admins get edit/delete buttons in the book details window.
        public bool IsAdmin { get; set; }

        // Set by Form1: true while a librarian or admin is logged in (shows the barcode buttons in the details window).
        public bool IsStaff { get; set; }

        private readonly BookService _books = new BookService();
        private InputBox txtKeyword, txtYear;
        private SelectBox cboGenre, cboLanguage;
        private Toggle tgAvailable;
        private DataGridView grid;
        private Label lblCount, lblEmpty;
        private bool _loading;

        private class GenreItem
        {
            public string Code; public string Name;
            public GenreItem(string c, string n) { Code = c; Name = n; }
            public override string ToString() { return Name; }
        }

        public SearchView()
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
            titles.Controls.Add(new Label { Text = "Find your next read", Font = Theme.Title, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0) });
            titles.Controls.Add(new Label { Text = "Search by title, author, publisher or code, then double-click a book for full details.", Font = Theme.Base, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(2, 2, 0, 0) });
            lblCount = new Label
            {
                Text = "",
                Font = Theme.Semibold,
                ForeColor = Theme.Primary,
                BackColor = Theme.PrimarySoft,
                Padding = new Padding(14, 6, 14, 6),
                AutoSize = true,
                Anchor = AnchorStyles.Right
            };
            head.Controls.Add(titles, 0, 0);
            head.Controls.Add(lblCount, 1, 0);

            // ---- filter card ----
            var filterCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(18, 0, 18, 0), Margin = new Padding(0, 0, 0, 16) };
            var f = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1 };
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120F));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            f.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            txtKeyword = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            txtKeyword.SetPlaceholder("Search books...");
            txtKeyword.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { RunSearch(); e.SuppressKeyPress = true; } };

            cboGenre = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(10, 0, 0, 0), Placeholder = "All genres" };
            cboLanguage = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(10, 0, 0, 0), Placeholder = "All languages" };

            txtYear = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(10, 0, 0, 0), MaxLength = 4 };
            txtYear.SetPlaceholder("Year");
            txtYear.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { RunSearch(); e.SuppressKeyPress = true; } };

            tgAvailable = new Toggle { Text = "Available only", Anchor = AnchorStyles.Left, Margin = new Padding(16, 0, 0, 0) };
            var btnSearch = new RButton("Search", BtnKind.Primary) { Anchor = AnchorStyles.Left, Margin = new Padding(16, 0, 0, 0), MinimumSize = new Size(110, 46) };
            btnSearch.Click += delegate { RunSearch(); };

            cboGenre.SelectedIndexChanged += delegate { if (!_loading) RunSearch(); };
            cboLanguage.SelectedIndexChanged += delegate { if (!_loading) RunSearch(); };
            tgAvailable.CheckedChanged += delegate { if (!_loading) RunSearch(); };

            f.Controls.Add(txtKeyword, 0, 0);
            f.Controls.Add(cboGenre, 1, 0);
            f.Controls.Add(cboLanguage, 2, 0);
            f.Controls.Add(txtYear, 3, 0);
            f.Controls.Add(tgAvailable, 4, 0);
            f.Controls.Add(btnSearch, 5, 0);
            filterCard.Controls.Add(f);

            // ---- results card ----
            var gridCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(10) };
            grid = new DataGridView { Dock = DockStyle.Fill };
            Theme.StyleGrid(grid);
            grid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || grid.Columns[e.ColumnIndex].Name != "Available" || e.Value == null) return;
                long n;
                if (long.TryParse(e.Value.ToString(), out n))
                {
                    e.CellStyle.ForeColor = n > 0 ? Theme.Success : Theme.Danger;
                    e.CellStyle.Font = Theme.Semibold;
                }
            };
            // Click a column header to sort; click it again to flip ascending / descending.
            // Double-click a row (or press Enter) to open the full book details.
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
                Text = "No books match your search.\nTry a different keyword or clear a filter.",
                Visible = false
            };
            gridCard.Controls.Add(lblEmpty);
            gridCard.Controls.Add(grid);

            root.Controls.Add(head, 0, 0);
            root.Controls.Add(filterCard, 0, 1);
            root.Controls.Add(gridCard, 0, 2);
            Controls.Add(root);

            Load += delegate { LoadFilters(); RunSearch(); };
        }

        private void OpenDetails(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= grid.Rows.Count) return;
            string code = Convert.ToString(grid.Rows[rowIndex].Cells["Code"].Value);
            try
            {
                var details = _books.GetDetails(code);
                if (details == null)
                {
                    MessageBox.Show("That book no longer exists.", "BookRow");
                    RunSearch();
                    return;
                }
                using (var f = new BookDetailsForm(details, IsAdmin, IsStaff || IsAdmin))
                {
                    f.ShowDialog(FindForm());
                    if (f.Changed) RunSearch();
                }
            }
            catch (Exception ex) { MessageBox.Show("Could not load book details: " + ex.Message, "BookRow"); }
        }

        private void LoadFilters()
        {
            _loading = true;
            try
            {
                cboGenre.Items.Clear();
                cboGenre.Items.Add(new GenreItem("", "All genres"));
                foreach (var g in _books.GetGenres()) cboGenre.Items.Add(new GenreItem(g.Key, g.Value));
                cboGenre.SelectedIndex = 0;

                cboLanguage.Items.Clear();
                cboLanguage.Items.Add("All languages");
                foreach (var l in _books.GetLanguages()) cboLanguage.Items.Add(l);
                cboLanguage.SelectedIndex = 0;
            }
            catch (Exception ex) { MessageBox.Show("Could not load filters: " + ex.Message, "BookRow"); }
            finally { _loading = false; }
        }

        public void RunSearch()
        {
            try
            {
                var genre = cboGenre.SelectedItem as GenreItem;
                int y;
                var filter = new BookSearchFilter
                {
                    Keyword = txtKeyword.Text,
                    GenreCode = genre == null ? null : genre.Code,
                    Language = cboLanguage.SelectedIndex > 0 ? cboLanguage.SelectedItem.ToString() : null,
                    PublishedYear = int.TryParse(txtYear.Text.Trim(), out y) ? (int?)y : null,
                    AvailableOnly = tgAvailable.Checked
                };
                var dt = _books.Search(filter);
                // remember the current sort so a new search keeps it
                string sortName = grid.SortedColumn != null ? grid.SortedColumn.Name : null;
                SortOrder sortOrder = grid.SortOrder;

                grid.DataSource = dt;
                foreach (DataGridViewColumn col in grid.Columns) col.SortMode = DataGridViewColumnSortMode.Automatic;
                if (sortName != null && sortOrder != SortOrder.None && grid.Columns.Contains(sortName))
                    grid.Sort(grid.Columns[sortName], sortOrder == SortOrder.Descending ? ListSortDirection.Descending : ListSortDirection.Ascending);

                bool empty = dt.Rows.Count == 0;
                grid.Visible = !empty;
                lblEmpty.Visible = empty;
                lblCount.Text = dt.Rows.Count + (dt.Rows.Count == 1 ? " book" : " books");
            }
            catch (Exception ex) { MessageBox.Show("Search failed: " + ex.Message, "BookRow"); }
        }
    }
}