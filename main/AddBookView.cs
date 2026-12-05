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

        private const int HeightCompact = 1165;   // scroll height with the custom-barcodes box hidden
        private const int HeightExpanded = 1320;  // ...and shown

        private readonly BookService _books = new BookService();
        private InputBox txtCode, txtTitle, txtSubtitle, txtPublisher, txtYear, txtEdition, txtLanguage, txtAuthors, txtShelf, txtAutoCopies;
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
            AutoScrollMinSize = new Size(900, HeightCompact);

            var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Padding = new Padding(0, 28, 0, 28) };
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 760F));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(36, 32, 36, 28) };
            outer.Controls.Add(card, 1, 0);

            const int rowCount = 26;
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
            txtAutoCopies = Field("e.g. 3"); txtAutoCopies.MaxLength = 3;
            txtShelf = Field("e.g. B-2");

            txtCode.Margin = new Padding(0, 0, 0, 4);
            txtTitle.Margin = new Padding(0, 0, 0, 4);
            txtSubtitle.Margin = new Padding(0, 0, 0, 4);
            txtPublisher.Margin = new Padding(0, 0, 8, 4); txtYear.Margin = new Padding(8, 0, 0, 4);
            txtEdition.Margin = new Padding(0, 0, 8, 4); txtLanguage.Margin = new Padding(8, 0, 0, 4);
            txtAuthors.Margin = new Padding(0, 0, 0, 4);
            txtAutoCopies.Margin = new Padding(0, 0, 8, 4); txtShelf.Margin = new Padding(8, 0, 0, 4);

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

            // Copies: barcodes are generated automatically; the manual box is tucked away behind a link.
            var copiesHint = new Label { Text = "Each copy gets its own barcode (e.g. 1000021) that is scanned at checkout.", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(2, 2, 0, 6) };

            var capBarcodes = Theme.Caption("Your own barcodes");
            txtBarcodes = new TextBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Multiline = true,
                Height = 90,
                Font = Theme.Base,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, 4),
                Visible = false
            };
            var barcodeHint = new Label { Text = "One barcode per line (scan or type). These are added on top of any generated copies.", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(2, 2, 0, 10), Visible = false };
            capBarcodes.Visible = false;

            var indigo = Color.FromArgb(79, 70, 229);
            var linkOwn = new LinkLabel { Text = "Use my own barcodes instead", Font = Theme.Small, AutoSize = true, LinkColor = indigo, ActiveLinkColor = indigo, Margin = new Padding(2, 4, 0, 10) };
            linkOwn.LinkClicked += delegate
            {
                bool show = !txtBarcodes.Visible;
                capBarcodes.Visible = txtBarcodes.Visible = barcodeHint.Visible = show;
                linkOwn.Text = show ? "Hide my own barcodes" : "Use my own barcodes instead";
                AutoScrollMinSize = new Size(900, show ? HeightExpanded : HeightCompact);
            };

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
            Put(t, Theme.Caption("Number of copies"), 0, row, 1); Put(t, Theme.Caption("Shelf location"), 1, row++, 1);
            Put(t, txtAutoCopies, 0, row, 1); Put(t, txtShelf, 1, row++, 1);
            Put(t, copiesHint, 0, row++, 2);
            Put(t, linkOwn, 0, row++, 2);
            Put(t, capBarcodes, 0, row++, 2);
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

            int autoCopies = 0;
            if (txtAutoCopies.Text.Trim().Length > 0)
            {
                if (!int.TryParse(txtAutoCopies.Text.Trim(), out autoCopies) || autoCopies < 0 || autoCopies > 100)
                { lblResult.ShowMessage("Number of copies must be a number from 0 to 100.", false); return; }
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
                // Generated barcodes continue from the highest numeric barcode already in the database.
                if (autoCopies > 0) barcodes.AddRange(_books.NextBarcodes(autoCopies, barcodes));

                string savedTitle = txtTitle.Text.Trim();
                string saved = _books.RegisterBook(new Book
                {
                    Code = txtCode.Text,
                    Title = savedTitle,
                    Subtitle = txtSubtitle.Text.Trim().Length == 0 ? null : txtSubtitle.Text.Trim(),
                    Publisher = txtPublisher.Text.Trim().Length == 0 ? null : txtPublisher.Text.Trim(),
                    PublishedYear = year,
                    Edition = txtEdition.Text.Trim().Length == 0 ? null : txtEdition.Text.Trim(),
                    Language = txtLanguage.Text.Trim().Length == 0 ? null : txtLanguage.Text.Trim()
                }, authorNames, genreCodes, barcodes, txtShelf.Text.Trim().Length == 0 ? null : txtShelf.Text.Trim());

                lblResult.ShowMessage("Added \"" + savedTitle + "\".  Book code: " + saved +
                    (barcodes.Count > 0 ? "   (" + barcodes.Count + " cop" + (barcodes.Count == 1 ? "y" : "ies") + " added)" : ""), true);

                txtCode.Clear(); txtTitle.Clear(); txtSubtitle.Clear(); txtPublisher.Clear();
                txtYear.Clear(); txtEdition.Clear(); txtLanguage.Clear(); txtAuthors.Clear();
                txtShelf.Clear(); txtBarcodes.Clear(); txtAutoCopies.Clear();
                for (int i = 0; i < clbGenres.Items.Count; i++) clbGenres.SetItemChecked(i, false);
                txtTitle.Focus();

                if (barcodes.Count > 0 && MessageBox.Show(this,
                        "Show barcode labels for the " + barcodes.Count + " new cop" + (barcodes.Count == 1 ? "y" : "ies") + "?",
                        "Barcode labels", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    using (var f = new BarcodeLabelForm(savedTitle, barcodes)) f.ShowDialog(this);
                }

                if (BookRegistered != null) BookRegistered(saved);
            }
            catch (InvalidOperationException ex) { lblResult.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblResult.ShowMessage("Could not add book: " + ex.Message, false); }
        }
    }
}