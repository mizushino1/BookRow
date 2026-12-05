using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    // Librarian: add a new title to the catalog, with authors, genres and optional copies.
    public class AddBookView : UserControl
    {
        public event Action<string> BookRegistered;

        private readonly BookService _books = new BookService();
        private InputBox txtCode, txtTitle, txtSubtitle, txtPublisher, txtYear, txtEdition, txtLanguage, txtAuthors, txtShelf;
        private TextBox txtBarcodes;
        private CheckedListBox clbGenres;
        private InputBox txtNewGenre;
        private AlertLabel lblResult;

        public AddBookView()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            Font = Theme.Base;
            AutoScroll = true;
            AutoScrollMinSize = new Size(900, 960);

            var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Padding = new Padding(0, 28, 0, 28) };
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 760F));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(36, 32, 36, 28) };
            outer.Controls.Add(card, 1, 0);

            const int rowCount = 24;
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = rowCount };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            for (int i = 0; i < rowCount; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            txtCode = Field("Leave blank to auto-generate (e.g. B0007)");
            txtTitle = Field("e.g. Clean Code");
            txtSubtitle = Field("Optional");
            txtPublisher = Field("e.g. Prentice Hall");
            txtYear = Field("e.g. 2008"); txtYear.MaxLength = 4;
            txtEdition = Field("e.g. 1st");
            txtLanguage = Field("e.g. English");
            txtAuthors = Field("Comma-separated, e.g. Robert Martin, Jane Doe");
            txtShelf = Field("e.g. B-2 (applied to all copies below)");

            txtCode.Margin = new Padding(0, 0, 0, 4);
            txtTitle.Margin = new Padding(0, 0, 0, 4);
            txtSubtitle.Margin = new Padding(0, 0, 0, 4);
            txtPublisher.Margin = new Padding(0, 0, 8, 4); txtYear.Margin = new Padding(8, 0, 0, 4);
            txtEdition.Margin = new Padding(0, 0, 8, 4); txtLanguage.Margin = new Padding(8, 0, 0, 4);
            txtAuthors.Margin = new Padding(0, 0, 0, 4);
            txtShelf.Margin = new Padding(0, 0, 0, 4);

            clbGenres = new CheckedListBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Height = 110, Font = Theme.Base, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 0, 0, 4) };
            foreach (var g in _books.GetGenres()) clbGenres.Items.Add(new GenreItem(g.Key, g.Value));

            // "Add a new genre" row: text box + button, sits right under the genre checklist
            txtNewGenre = Field("New genre name");
            txtNewGenre.Anchor = AnchorStyles.Left;
            txtNewGenre.Width = 300;
            txtNewGenre.Margin = new Padding(0, 0, 8, 0);
            var btnGenre = new RButton("Add genre", BtnKind.Primary) { MinimumSize = new Size(120, 40), Margin = new Padding(0) };
            btnGenre.Click += BtnAddGenre_Click;
            var genreRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
            genreRow.Controls.Add(txtNewGenre);
            genreRow.Controls.Add(btnGenre);

            txtBarcodes = new TextBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Multiline = true,
                Height = 90,
                Font = Theme.Base,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, 4)
            };
            var barcodeHint = new Label { Text = "Optional: one barcode per line (scan or type) to add copies right away.", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(2, 2, 0, 10) };

            var btn = new RButton("Add book to catalog", BtnKind.Primary) { Anchor = AnchorStyles.Left, MinimumSize = new Size(220, 50), Margin = new Padding(0, 10, 0, 0) };
            btn.Click += BtnAdd_Click;
            lblResult = new AlertLabel { MaximumSize = new Size(680, 0) };

            int row = 0;
            Put(t, Theme.HeadingLabel("Add a new book"), 0, row++, 2);
            Put(t, Theme.MutedLabel("Register a title, its authors, genres, and (optionally) its physical copies."), 0, row++, 2);
            Put(t, Theme.Caption("Book code"), 0, row++, 2);
            Put(t, txtCode, 0, row++, 2);
            Put(t, Theme.Caption("Title"), 0, row++, 2);
            Put(t, txtTitle, 0, row++, 2);
            Put(t, Theme.Caption("Subtitle"), 0, row++, 2);
            Put(t, txtSubtitle, 0, row++, 2);
            Put(t, Theme.Caption("Publisher"), 0, row, 1); Put(t, Theme.Caption("Published year"), 1, row++, 1);
            Put(t, txtPublisher, 0, row, 1); Put(t, txtYear, 1, row++, 1);
            Put(t, Theme.Caption("Edition"), 0, row, 1); Put(t, Theme.Caption("Language"), 1, row++, 1);
            Put(t, txtEdition, 0, row, 1); Put(t, txtLanguage, 1, row++, 1);
            Put(t, Theme.Caption("Authors"), 0, row++, 2);
            Put(t, txtAuthors, 0, row++, 2);
            Put(t, Theme.Caption("Genres"), 0, row++, 2);
            Put(t, clbGenres, 0, row++, 2);
            Put(t, genreRow, 0, row++, 2);
            Put(t, Theme.Caption("Shelf location"), 0, row++, 2);
            Put(t, txtShelf, 0, row++, 2);
            Put(t, Theme.Caption("Copy barcodes"), 0, row++, 2);
            Put(t, txtBarcodes, 0, row++, 2);
            Put(t, barcodeHint, 0, row++, 2);
            Put(t, btn, 0, row++, 2);
            Put(t, lblResult, 0, row++, 2);

            card.Controls.Add(t);
            Controls.Add(outer);
        }

        private class GenreItem
        {
            public string Code; public string Name;
            public GenreItem(string c, string n) { Code = c; Name = n; }
            public override string ToString() { return Name; }
        }

        private static InputBox Field(string placeholder)
        {
            var b = new InputBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            b.SetPlaceholder(placeholder);
            return b;
        }

        private static void Put(TableLayoutPanel t, Control c, int col, int row, int span)
        {
            t.Controls.Add(c, col, row);
            if (span > 1) t.SetColumnSpan(c, span);
        }

        private void BtnAddGenre_Click(object sender, EventArgs e)
        {
            lblResult.Clear();
            try
            {
                string name = txtNewGenre.Text.Trim();
                string code = _books.AddGenre(name);
                int idx = clbGenres.Items.Add(new GenreItem(code, name));
                clbGenres.SetItemChecked(idx, true);
                clbGenres.TopIndex = idx;
                txtNewGenre.Clear();
                lblResult.ShowMessage("Genre \"" + name + "\" added (" + code + ").", true);
            }
            catch (InvalidOperationException ex) { lblResult.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblResult.ShowMessage("Could not add genre: " + ex.Message, false); }
        }

        private void BtnAdd_Click(object sender, EventArgs e)
        {
            lblResult.Clear();
            if (string.IsNullOrWhiteSpace(txtTitle.Text))
            { lblResult.ShowMessage("Title is required.", false); return; }

            int? year = null;
            if (txtYear.Text.Trim().Length > 0)
            {
                int y;
                if (!int.TryParse(txtYear.Text.Trim(), out y))
                { lblResult.ShowMessage("Published year must be a number.", false); return; }
                year = y;
            }

            var authorNames = new List<string>();
            foreach (var part in txtAuthors.Text.Split(',')) if (!string.IsNullOrWhiteSpace(part)) authorNames.Add(part.Trim());

            var genreCodes = new List<string>();
            foreach (var item in clbGenres.CheckedItems) genreCodes.Add(((GenreItem)item).Code);

            var barcodes = new List<string>();
            foreach (var line in txtBarcodes.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                if (!string.IsNullOrWhiteSpace(line)) barcodes.Add(line.Trim());

            try
            {
                string saved = _books.RegisterBook(new Book
                {
                    Code = txtCode.Text,
                    Title = txtTitle.Text.Trim(),
                    Subtitle = txtSubtitle.Text.Trim().Length == 0 ? null : txtSubtitle.Text.Trim(),
                    Publisher = txtPublisher.Text.Trim().Length == 0 ? null : txtPublisher.Text.Trim(),
                    PublishedYear = year,
                    Edition = txtEdition.Text.Trim().Length == 0 ? null : txtEdition.Text.Trim(),
                    Language = txtLanguage.Text.Trim().Length == 0 ? null : txtLanguage.Text.Trim()
                }, authorNames, genreCodes, barcodes, txtShelf.Text.Trim().Length == 0 ? null : txtShelf.Text.Trim());

                lblResult.ShowMessage("Added \"" + txtTitle.Text.Trim() + "\".  Book code: " + saved +
                    (barcodes.Count > 0 ? "   (" + barcodes.Count + " cop" + (barcodes.Count == 1 ? "y" : "ies") + " added)" : ""), true);

                txtCode.Clear(); txtTitle.Clear(); txtSubtitle.Clear(); txtPublisher.Clear();
                txtYear.Clear(); txtEdition.Clear(); txtLanguage.Clear(); txtAuthors.Clear();
                txtShelf.Clear(); txtBarcodes.Clear();
                for (int i = 0; i < clbGenres.Items.Count; i++) clbGenres.SetItemChecked(i, false);
                txtTitle.Focus();
                if (BookRegistered != null) BookRegistered(saved);
            }
            catch (InvalidOperationException ex) { lblResult.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblResult.ShowMessage("Could not add book: " + ex.Message, false); }
        }
    }
}