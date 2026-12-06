using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace main
{
    // Admin: edit a title's details, authors and genres (the book code never changes).
    public class BookEditForm : ModalForm
    {
        private readonly BookDetails _d;
        private readonly BookService _books = new BookService();
        private InputBox txtCode, txtTitle, txtSubtitle, txtPublisher, txtYear, txtEdition, txtLanguage, txtAuthors;
        private CheckedListBox clbGenres;
        private AlertLabel lblError;

        // The book code after saving (it may have been changed).
        public string NewCode { get; private set; }

        private class GenreItem
        {
            public string Code; public string Name;
            public GenreItem(string c, string n) { Code = c; Name = n; }
            public override string ToString() { return Name; }
        }

        public BookEditForm(BookDetails d) : base("Edit book", 660, 840)
        {
            _d = d;

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 22, Padding = new Padding(32, 26, 32, 22) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            for (int i = 0; i < 22; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            txtCode = Field("e.g. B0007"); txtCode.MaxLength = 20; txtCode.Text = d.Book.Code;
            txtCode.Margin = new Padding(0, 0, 0, 4);
            txtTitle = Field("Title"); txtTitle.Text = d.Book.Title;
            txtSubtitle = Field("Optional"); txtSubtitle.Text = d.Book.Subtitle ?? "";
            txtPublisher = Field("e.g. Prentice Hall"); txtPublisher.Text = d.Book.Publisher ?? "";
            txtYear = Field("e.g. 2008"); txtYear.MaxLength = 4; txtYear.Text = d.Book.PublishedYear.HasValue ? d.Book.PublishedYear.Value.ToString() : "";
            txtEdition = Field("e.g. 1st"); txtEdition.Text = d.Book.Edition ?? "";
            txtLanguage = Field("e.g. English"); txtLanguage.Text = d.Book.Language ?? "";
            txtAuthors = Field("Comma-separated, e.g. Robert Martin, Jane Doe"); txtAuthors.Text = d.Authors ?? "";

            txtTitle.Margin = new Padding(0, 0, 0, 4);
            txtSubtitle.Margin = new Padding(0, 0, 0, 4);
            txtPublisher.Margin = new Padding(0, 0, 8, 4); txtYear.Margin = new Padding(8, 0, 0, 4);
            txtEdition.Margin = new Padding(0, 0, 8, 4); txtLanguage.Margin = new Padding(8, 0, 0, 4);
            txtAuthors.Margin = new Padding(0, 0, 0, 4);

            clbGenres = new CheckedListBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Height = 120, Font = Theme.Base, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 0, 0, 4) };
            try
            {
                var current = new HashSet<string>(_books.GetBookGenreCodes(d.Book.Code));
                foreach (var g in _books.GetGenres())
                    clbGenres.SetItemChecked(clbGenres.Items.Add(new GenreItem(g.Key, g.Value)), current.Contains(g.Key));
            }
            catch (Exception ex) { MessageBox.Show("Could not load genres: " + ex.Message, "BookRow"); }

            lblError = new AlertLabel { MaximumSize = new Size(580, 0) };

            var btnSave = new RButton("Save changes", BtnKind.Primary) { MinimumSize = new Size(150, 46), Margin = new Padding(0, 0, 10, 0) };
            btnSave.Click += delegate { Save(); };
            var btnCancel = new RButton("Cancel", BtnKind.Secondary) { MinimumSize = new Size(100, 46), Margin = new Padding(0) };
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 16, 0, 0) };
            buttons.Controls.Add(btnSave);
            buttons.Controls.Add(btnCancel);

            int r = 0;
            Put(t, Theme.HeadingLabel("Edit book"), 0, r++, 2);
            Put(t, Theme.MutedLabel("Changing the book code also updates it on every copy."), 0, r++, 2);
            Put(t, Theme.Caption("Book code"), 0, r++, 2);
            Put(t, txtCode, 0, r++, 2);
            Put(t, Theme.Caption("Title"), 0, r++, 2);
            Put(t, txtTitle, 0, r++, 2);
            Put(t, Theme.Caption("Subtitle"), 0, r++, 2);
            Put(t, txtSubtitle, 0, r++, 2);
            Put(t, Theme.Caption("Publisher"), 0, r, 1); Put(t, Theme.Caption("Published year"), 1, r++, 1);
            Put(t, txtPublisher, 0, r, 1); Put(t, txtYear, 1, r++, 1);
            Put(t, Theme.Caption("Edition"), 0, r, 1); Put(t, Theme.Caption("Language"), 1, r++, 1);
            Put(t, txtEdition, 0, r, 1); Put(t, txtLanguage, 1, r++, 1);
            Put(t, Theme.Caption("Authors"), 0, r++, 2);
            Put(t, txtAuthors, 0, r++, 2);
            Put(t, Theme.Caption("Genres"), 0, r++, 2);
            Put(t, clbGenres, 0, r++, 2);
            Put(t, lblError, 0, r++, 2);
            Put(t, buttons, 0, r++, 2);
            Controls.Add(t);

            Shown += delegate { txtTitle.Focus(); };
        }

        private static string OrNull(string s) { s = s.Trim(); return s.Length == 0 ? null : s; }

        private void Save()
        {
            lblError.Clear();
            string code = txtCode.Text.Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9_-]{3,20}$"))
            { lblError.ShowMessage("The book code should be 3 to 20 letters, numbers, - or _.", false); return; }
            if (string.IsNullOrWhiteSpace(txtTitle.Text)) { lblError.ShowMessage("Title is required.", false); return; }

            int? year = null;
            if (txtYear.Text.Trim().Length > 0)
            {
                int y;
                if (!int.TryParse(txtYear.Text.Trim(), out y)) { lblError.ShowMessage("Published year must be a number.", false); return; }
                year = y;
            }

            var authors = new List<string>();
            foreach (var part in txtAuthors.Text.Split(','))
                if (!string.IsNullOrWhiteSpace(part)) authors.Add(part.Trim());

            var genres = new List<string>();
            foreach (var item in clbGenres.CheckedItems) genres.Add(((GenreItem)item).Code);

            try
            {
                NewCode = _books.UpdateBook(_d.Book.Code, new Book
                {
                    Code = code,
                    Title = txtTitle.Text.Trim(),
                    Subtitle = OrNull(txtSubtitle.Text),
                    Publisher = OrNull(txtPublisher.Text),
                    PublishedYear = year,
                    Edition = OrNull(txtEdition.Text),
                    Language = OrNull(txtLanguage.Text)
                }, authors, genres);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (InvalidOperationException ex) { lblError.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblError.ShowMessage("Could not save the book: " + ex.Message, false); }
        }
    }

    // Admin: add a copy (barcode == null) or edit one (barcode, shelf and, if it isn't on loan, status).
    public class CopyEditForm : ModalForm
    {
        private readonly string _bookCode, _oldBarcode;
        private readonly bool _onLoan;
        private readonly BookService _books = new BookService();
        private InputBox txtBarcode, txtShelf;
        private SelectBox cboStatus;
        private AlertLabel lblError;

        public CopyEditForm(string bookCode, string barcode, string shelf, string status)
            : base(barcode == null ? "Add copy" : "Edit copy", 460, barcode == null ? 440 : 560)
        {
            _bookCode = bookCode;
            _oldBarcode = barcode;
            _onLoan = status == "borrowed";
            bool isNew = barcode == null;

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 12, Padding = new Padding(32, 28, 32, 24) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 12; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            txtBarcode = Field("Scan or type the barcode");
            txtShelf = Field("e.g. B-2");
            txtShelf.Text = shelf ?? "";
            if (isNew)
            {
                try { txtBarcode.Text = _books.NextBarcodes(1, null)[0]; } catch { }
            }
            else txtBarcode.Text = barcode;

            cboStatus = new SelectBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Placeholder = "Select status" };
            cboStatus.Items.AddRange(new object[] { "available", "lost", "damaged" });
            if (!isNew && !_onLoan)
            {
                int idx = cboStatus.Items.IndexOf(status);
                if (idx < 0) { cboStatus.Items.Add(status); idx = cboStatus.Items.Count - 1; }
                cboStatus.SelectedIndex = idx;
            }

            lblError = new AlertLabel { MaximumSize = new Size(390, 0) };

            var btnSave = new RButton(isNew ? "Add copy" : "Save changes", BtnKind.Primary) { MinimumSize = new Size(140, 46), Margin = new Padding(0, 0, 10, 0) };
            btnSave.Click += delegate { Save(); };
            var btnCancel = new RButton("Cancel", BtnKind.Secondary) { MinimumSize = new Size(100, 46), Margin = new Padding(0) };
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 18, 0, 0) };
            buttons.Controls.Add(btnSave);
            buttons.Controls.Add(btnCancel);

            EnterTo(txtBarcode, delegate { txtShelf.Focus(); });
            EnterTo(txtShelf, Save);

            int r = 0;
            t.Controls.Add(Theme.HeadingLabel(isNew ? "Add a copy" : "Edit copy"), 0, r++);
            t.Controls.Add(Theme.MutedLabel(isNew ? "Each copy needs its own barcode." : "Change the barcode, shelf or status of this copy."), 0, r++);
            t.Controls.Add(Theme.Caption("Barcode"), 0, r++);
            t.Controls.Add(txtBarcode, 0, r++);
            t.Controls.Add(Theme.Caption("Shelf location"), 0, r++);
            t.Controls.Add(txtShelf, 0, r++);
            if (!isNew)
            {
                t.Controls.Add(Theme.Caption("Status"), 0, r++);
                if (_onLoan)
                    t.Controls.Add(new Label { Text = "On loan right now. Return it from Circulation before changing its status.", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(390, 0), Margin = new Padding(2, 2, 0, 0) }, 0, r++);
                else
                    t.Controls.Add(cboStatus, 0, r++);
            }
            t.Controls.Add(lblError, 0, r++);
            t.Controls.Add(buttons, 0, r++);
            Controls.Add(t);

            Shown += delegate { txtBarcode.Focus(); };
        }

        private void Save()
        {
            lblError.Clear();
            try
            {
                if (_oldBarcode == null) _books.AddCopy(_bookCode, txtBarcode.Text, txtShelf.Text);
                else _books.UpdateCopy(_oldBarcode, txtBarcode.Text, txtShelf.Text, _onLoan ? null : cboStatus.SelectedItem as string);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (InvalidOperationException ex) { lblError.ShowMessage(ex.Message, false); }
            catch (Exception ex) { lblError.ShowMessage("Could not save the copy: " + ex.Message, false); }
        }
    }
}