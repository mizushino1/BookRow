using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Npgsql;

namespace main
{
    // Daily circulation report. Read from the loans table, so it stays after logout.
    public class ActivityPanel : UserControl
    {
        private readonly DateTimePicker picker;
        private readonly Label lblSummary, lblMessage;
        private readonly ListView list;

        public ActivityPanel()
        {
            BackColor = Theme.Bg;
            Font = Theme.Base;

            var card = new Card { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(28, 24, 28, 20) };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 4; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            picker = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "ddd, MMM dd, yyyy", Width = 220 };
            picker.ValueChanged += delegate { LoadDay(); };
            var today = new RButton("Today", BtnKind.Secondary) { MinimumSize = new Size(90, 36), Margin = new Padding(10, 0, 0, 0) };
            today.Click += delegate { picker.Value = DateTime.Today; LoadDay(); };
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 12, 0, 0) };
            row.Controls.Add(picker);
            row.Controls.Add(today);

            lblSummary = new Label { AutoSize = true, Font = Theme.Heading, ForeColor = Theme.Text, Margin = new Padding(0, 14, 0, 8) };
            lblMessage = new Label { AutoSize = true, MaximumSize = new Size(520, 0), Padding = new Padding(10, 6, 10, 6), Margin = new Padding(0, 0, 0, 8), Visible = false };

            list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                BorderStyle = BorderStyle.None,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                Font = Theme.Base,
                BackColor = Theme.Surface,
                SmallImageList = new ImageList { ImageSize = new Size(1, 36) }
            };
            list.Columns.Add("Action", 100);
            list.Columns.Add("Book", 220);
            list.Columns.Add("Borrower", 160);
            list.Columns.Add("Barcode", 100);
            list.Columns.Add("Note", 150);

            t.Controls.Add(Theme.HeadingLabel("Activity"), 0, 0);
            t.Controls.Add(row, 0, 1);
            t.Controls.Add(lblSummary, 0, 2);
            t.Controls.Add(lblMessage, 0, 3);
            t.Controls.Add(list, 0, 4);
            card.Controls.Add(t);
            Controls.Add(card);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && !DesignMode) LoadDay();
        }

        // Back to today with no message (used on logout).
        public void ShowToday()
        {
            lblMessage.Visible = false;
            picker.Value = DateTime.Today;
            LoadDay();
        }

        // Result of the last action, then refresh the list.
        public void ShowMessage(bool ok, string message)
        {
            lblMessage.Text = message;
            lblMessage.ForeColor = ok ? Theme.Success : Theme.Danger;
            lblMessage.BackColor = ok ? Theme.SuccessSoft : Theme.DangerSoft;
            lblMessage.Visible = true;
            picker.Value = DateTime.Today;
            LoadDay();
        }

        private void LoadDay()
        {
            const string sql = @"
                SELECT x.action, b.title, cl.first_name || ' ' || cl.last_name, c.barcode, x.note, c.copy_id
                FROM (
                    SELECT loan_id, copy_id, client_code, 'Checkout' AS action,
                           'Due ' || to_char(due_date, 'Mon DD') AS note
                    FROM loans WHERE date_borrowed = CAST(@d AS date)
                    UNION ALL
                    SELECT l.loan_id, l.copy_id, l.client_code, 'Return',
                           CASE WHEN EXISTS (SELECT 1 FROM payments p WHERE p.loan_id = l.loan_id AND p.status = 'pending')
                                THEN 'Payment pending'
                                WHEN l.date_returned > l.due_date THEN 'Returned late'
                                ELSE 'Returned' END
                    FROM loans l WHERE l.date_returned = CAST(@d AS date)
                ) x
                JOIN copies c ON c.copy_id = x.copy_id
                JOIN books b ON b.book_code = c.book_code
                JOIN clients cl ON cl.client_code = x.client_code
                ORDER BY x.loan_id DESC, x.action DESC";
            try
            {
                list.Items.Clear();
                var copies = new HashSet<int>();
                int outs = 0, returns = 0;
                using (var conn = Db.Open())
                using (var cmd = new NpgsqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("d", picker.Value.Date);
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                        {
                            var item = new ListViewItem(r.GetString(0));
                            for (int i = 1; i <= 4; i++) item.SubItems.Add(r.GetString(i));
                            list.Items.Add(item);
                            copies.Add(r.GetInt32(5));
                            if (r.GetString(0) == "Checkout") outs++; else returns++;
                        }
                }
                lblSummary.Text = copies.Count == 0
                    ? "No books circulated on this day"
                    : Count(copies.Count, "book") + " circulated: " + Count(outs, "checkout") + ", " + Count(returns, "return");
            }
            catch (Exception ex) { lblSummary.Text = "Could not load activity"; MessageBox.Show(ex.Message, "BookRow"); }
        }

        private static string Count(int n, string word) { return n + " " + word + (n == 1 ? "" : "s"); }
    }
}
