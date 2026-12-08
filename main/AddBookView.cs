using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    // Librarian: add a new title to the catalog, or add copies to a title that already exists.
    public class AddBookView : UserControl
    {
        public event Action<string> BookRegistered;

        private const int HeightCompact = 1295;   // scroll height with the custom-barcodes box hidden
        private const int HeightExpanded = 1450;  // ...and shown

        private readonly BookService _books = new BookService();
        private InputBox txtTitle, txtSubtitle, txtPublisher, txtYear, txtEdition, txtLanguage, txtAuthors, txtShelf, txtAutoCopies;
        private TextBox txtBarcodes;
        private CheckedListBox clbGenres;
        private Card genreCard;
        private InputBox txtNewGenre;
        private AlertLabel lblResult;

        private CheckBox chkExisting;
        private ComboBox cmbBook;
        private Control capCode;
        private RButton btnGenre, btnSubmit;

        // Text shown in the dropdown / suggestions -> book_code
        private readonly Dictionary<string, string> _bookLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private string _loadedCode;   // book whose details are currently filled in (existing mode)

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

            const int rowCount = 27;
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = rowCount };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            for (int i = 0; i < rowCount; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // "Add copies to an existing book" switch + searchable book picker
            chkExisting = new CheckBox { Text = "Add copies to an existing book", AutoSize = true, Font = Theme.Base, Margin = new Padding(0, 4, 0, 8) };
            chkExisting.CheckedChanged += delegate { SetExistingMode(chkExisting.Checked); };

            capCode = Theme.Caption("Book code (auto-generated)");

            cmbBook = new ComboBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Font = Theme.Base,
                DropDownStyle = ComboBoxStyle.DropDown,          // typeable
                AutoCompleteMode = AutoCompleteMode.Suggest,     // suggestions while typing
                AutoCompleteSource = AutoCompleteSource.CustomSource,
                MaxDropDownItems = 12,
                DropDownWidth = 520,
                Margin = new Padding(0, 0, 0, 4),
                Enabled = false
            };
            cmbBook.TextChanged += CmbBook_TextChanged;

            txtTitle = Field("e.g. Clean Code");
            txtSubtitle = Field("Optional");
            txtPublisher = Field("e.g. Prentice Hall");
            txtYear = Field("e.g. 2008"); txtYear.MaxLength = 4;
            txtEdition = Field("e.g. 1st");
            txtLanguage = Field("e.g. English");
            txtAuthors = Field("Comma-separated, e.g. Robert Martin, Jane Doe");
            txtAutoCopies = Field("e.g. 3"); txtAutoCopies.MaxLength = 3;
            txtShelf = Field("e.g. B-2");

            txtTitle.Margin = new Padding(0, 0, 0, 4);
            txtSubtitle.Margin = new Padding(0, 0, 0, 4);
            txtPublisher.Margin = new Padding(0, 0, 8, 4); txtYear.Margin = new Padding(8, 0, 0, 4);
            txtEdition.Margin = new Padding(0, 0, 8, 4); txtLanguage.Margin = new Padding(8, 0, 0, 4);
            txtAuthors.Margin = new Padding(0, 0, 0, 4);
            txtAutoCopies.Margin = new Padding(0, 0, 8, 4); txtShelf.Margin = new Padding(8, 0, 0, 4);

            // Genre checklist sits inside a Card so it matches the rest of the screens
            clbGenres = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                Font = Theme.Base,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Surface,
                CheckOnClick = true,          // one click to check
                IntegralHeight = false
            };
            foreach (var g in _books.GetGenres()) clbGenres.Items.Add(new GenreItem(g.Key, g.Value));

            genreCard = new Card
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Height = 200,
                Padding = new Padding(14, 10, 14, 10),
                Margin = new Padding(0, 0, 0, 12)
            };
            genreCard.Controls.Add(clbGenres);

            // "Add a new genre" row: text box + button, same height and centred together
            txtNewGenre = Field("New genre name");
            txtNewGenre.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            txtNewGenre.Margin = new Padding(0, 0, 10, 0);
            btnGenre = new RButton("Add genre", BtnKind.Primary) { Anchor = AnchorStyles.Left, MinimumSize = new Size(130, 46), Margin = new Padding(0) };
            btnGenre.Click += BtnAddGenre_Click;
            var genreRow = new TableLayoutPanel { Anchor = AnchorStyles.Left | AnchorStyles.Right, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
            genreRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            genreRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            genreRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            genreRow.Controls.Add(txtNewGenre, 0, 0);
            genreRow.Controls.Add(btnGenre, 1, 0);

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

            btnSubmit = new RButton("Add book to catalog", BtnKind.Primary) { Anchor = AnchorStyles.Left, MinimumSize = new Size(220, 50), Margin = new Padding(0, 10, 0, 0) };
            btnSubmit.Click += BtnAdd_Click;
            lblResult = new AlertLabel { MaximumSize = new Size(680, 0) };

            int row = 0;
            Put(t, Theme.HeadingLabel("Add a new book"), 0, row++, 2);
            Put(t, Theme.MutedLabel("Register a title, its authors, genres, and (optionally) its physical copies."), 0, row++, 2);
            Put(t, chkExisting, 0, row++, 2);
            Put(t, capCode, 0, row++, 2);
            Put(t, cmbBook, 0, row++, 2);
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
            Put(t, genreCard, 0, row++, 2);
            Put(t, genreRow, 0, row++, 2);
            Put(t, Theme.Caption("Number of copies"), 0, row, 1); Put(t, Theme.Caption("Shelf location"), 1, row++, 1);
            Put(t, txtAutoCopies, 0, row, 1); Put(t, txtShelf, 1, row++, 1);
            Put(t, copiesHint, 0, row++, 2);
            Put(t, linkOwn, 0, row++, 2);
            Put(t, capBarcodes, 0, row++, 2);
            Put(t, txtBarcodes, 0, row++, 2);
            Put(t, barcodeHint, 0, row++, 2);
            Put(t, btnSubmit, 0, row++, 2);
            Put(t, lblResult, 0, row++, 2);

            card.Controls.Add(t);
            Controls.Add(outer);

            LoadBooks();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            // Pick up books added or deleted elsewhere (but don't disturb a book being worked on).
            if (Visible && !DesignMode && !chkExisting.Checked) LoadBooks();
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

        // ---------- Existing-book mode ----------
        // Fills the dropdown. Each book can be found by "B0007 - Clean Code" (code first)
        // or "Clean Code (B0007)" (title first), so typing either one gets suggestions.
        private void LoadBooks()
        {
            try
            {
                _bookLookup.Clear();
                cmbBook.Items.Clear();
                var suggestions = new AutoCompleteStringCollection();
                foreach (var b in _books.GetBookList())
                {
                    string byCode = b.Key + " - " + b.Value;
                    string byTitle = b.Value + " (" + b.Key + ")";
                    _bookLookup[byCode] = b.Key;
                    _bookLookup[byTitle] = b.Key;
                    cmbBook.Items.Add(byCode);
                    suggestions.Add(byCode);
                    suggestions.Add(byTitle);
                }
                cmbBook.AutoCompleteCustomSource = suggestions;
            }
            catch (Exception ex) { lblResult.ShowMessage("Could not load the book list: " + ex.Message, false); }
        }

        private void SetExistingMode(bool existing)
        {
            lblResult.Clear();
            if (existing) LoadBooks();

            cmbBook.Enabled = existing;
            capCode.Text = existing ? "Existing book (type a code or title, or pick from the list)" : "Book code (auto-generated)";
            btnSubmit.Text = existing ? "Add copies to book" : "Add book to catalog";

            // The details belong to the selected book, so they can't be edited in this mode.
            foreach (Control c in new Control[] { txtTitle, txtSubtitle, txtPublisher, txtYear, txtEdition, txtLanguage, txtAuthors, clbGenres, txtNewGenre, btnGenre })
                c.Enabled = !existing;

            cmbBook.Text = "";
            _loadedCode = null;
            ClearDetails();
            if (existing) cmbBook.Focus(); else txtTitle.Focus();
        }

        private void CmbBook_TextChanged(object sender, EventArgs e)
        {
            string code;
            if (_bookLookup.TryGetValue(cmbBook.Text.Trim(), out code))
            {
                if (code != _loadedCode) FillFromBook(code);
            }
            else if (_loadedCode != null)
            {
                _loadedCode = null;   // text no longer matches a book
                ClearDetails();
            }
        }

        private void FillFromBook(string code)
        {
            try
            {
                var d = _books.GetDetails(code);
                if (d == null) { lblResult.ShowMessage("That book no longer exists.", false); return; }

                _loadedCode = code;
                lblResult.Clear();
                txtTitle.Text = d.Book.Title ?? "";
                txtSubtitle.Text = d.Book.Subtitle ?? "";
                txtPublisher.Text = d.Book.Publisher ?? "";
                txtYear.Text = d.Book.PublishedYear.HasValue ? d.Book.PublishedYear.Value.ToString() : "";
                txtEdition.Text = d.Book.Edition ?? "";
                txtLanguage.Text = d.Book.Language ?? "";
                txtAuthors.Text = d.Authors ?? "";

                var genreCodes = _books.GetBookGenreCodes(code);
                for (int i = 0; i < clbGenres.Items.Count; i++)
                    clbGenres.SetItemChecked(i, genreCodes.Contains(((GenreItem)clbGenres.Items[i]).Code));
            }
            catch (Exception ex) { lblResult.ShowMessage("Could not load the book: " + ex.Message, false); }
        }

        private void ClearDetails()
        {
            txtTitle.Clear(); txtSubtitle.Clear(); txtPublisher.Clear();
            txtYear.Clear(); txtEdition.Clear(); txtLanguage.Clear(); txtAuthors.Clear();
            for (int i = 0; i < clbGenres.Items.Count; i++) clbGenres.SetItemChecked(i, false);
        }

        // ---------- Buttons ----------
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
            bool existing = chkExisting.Checked;

            int? year = null;
            if (existing)
            {
                if (_loadedCode == null)
                { lblResult.ShowMessage("Pick an existing book from the list.", false); return; }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(txtTitle.Text))
                { lblResult.ShowMessage("Title is required.", false); return; }

                if (txtYear.Text.Trim().Length > 0)
                {
                    int y;
                    if (!int.TryParse(txtYear.Text.Trim(), out y))
                    { lblResult.ShowMessage("Published year must be a number.", false); return; }
                    year = y;
                }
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

            if (existing && autoCopies == 0 && barcodes.Count == 0)
            { lblResult.ShowMessage("Enter a number of copies, or your own barcodes, to add.", false); return; }

            string shelf = txtShelf.Text.Trim().Length == 0 ? null : txtShelf.Text.Trim();

            try
            {
                // Generated barcodes continue from the highest numeric barcode already in the database.
                if (autoCopies > 0) barcodes.AddRange(_books.NextBarcodes(autoCopies, barcodes));

                string savedTitle = txtTitle.Text.Trim();
                string saved;

                if (existing)
                {
                    saved = _loadedCode;
                    int added = _books.AddCopies(saved, barcodes, shelf);
                    lblResult.ShowMessage("Added " + added + " cop" + (added == 1 ? "y" : "ies") + " to \"" + savedTitle + "\" (" + saved + ").", true);

                    // Keep the selected book so more copies can be added; clear only the copy inputs.
                    txtShelf.Clear(); txtBarcodes.Clear(); txtAutoCopies.Clear();
                    txtAutoCopies.Focus();
                }
                else
                {
                    saved = _books.RegisterBook(new Book
                    {
                        Code = null,   // always auto-generated (e.g. B0007)
                        Title = savedTitle,
                        Subtitle = txtSubtitle.Text.Trim().Length == 0 ? null : txtSubtitle.Text.Trim(),
                        Publisher = txtPublisher.Text.Trim().Length == 0 ? null : txtPublisher.Text.Trim(),
                        PublishedYear = year,
                        Edition = txtEdition.Text.Trim().Length == 0 ? null : txtEdition.Text.Trim(),
                        Language = txtLanguage.Text.Trim().Length == 0 ? null : txtLanguage.Text.Trim()
                    }, authorNames, genreCodes, barcodes, shelf);

                    lblResult.ShowMessage("Added \"" + savedTitle + "\".  Book code: " + saved +
                        (barcodes.Count > 0 ? "   (" + barcodes.Count + " cop" + (barcodes.Count == 1 ? "y" : "ies") + " added)" : ""), true);

                    ClearDetails();
                    txtShelf.Clear(); txtBarcodes.Clear(); txtAutoCopies.Clear();
                    txtTitle.Focus();
                    LoadBooks();   // the new title is now selectable in the dropdown
                }

                if (barcodes.Count > 0 && MessageBox.Show(this,
                        "Show barcode labels for the " + barcodes.Count + " new cop" + (barcodes.Count == 1 ? "y" : "ies") + "?",
                        "Barcode labels", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    using (var f = new BarcodeLabelForm(savedTitle, barcodes)) f.ShowDialog(this);
                }

                if (BookRegistered != null) BookRegistered(saved);
            }
            catch (InvalidOperationException ex) { lblResult.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblResult.ShowMessage("Could not add " + (existing ? "copies" : "book") + ": " + ex.Message, false); }
        }
    }
}