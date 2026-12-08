using System;
using System.Collections.Generic;

using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Npgsql;

namespace main
{
    // Daily circulation report. Read from the loans table, so it stays after logout.
    // Paged list + daily / monthly summary reports exported as PDF.
    public class ActivityPanel : UserControl
    {
        private const int PageSize = 15;

        private readonly DateTimePicker picker;
        private readonly Label lblSummary, lblMessage, lblPage;
        private readonly ListView list;
        private readonly RButton btnPrev, btnNext;

        private int page;       // zero-based current page
        private int totalRows;  // rows for the selected day (all pages)

        // Shared by the summary count and the page query so both always agree.
        private const string DayCte = @"
            WITH x AS (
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
            )";

        public ActivityPanel()
        {
            BackColor = Theme.Bg;
            Font = Theme.Base;

            var card = new Card { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(28, 24, 28, 20) };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < 4; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            picker = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "ddd, MMM dd, yyyy", Width = 220 };
            picker.ValueChanged += delegate { page = 0; LoadDay(); };

            var today = new RButton("Today", BtnKind.Secondary) { MinimumSize = new Size(90, 36), Margin = new Padding(10, 0, 0, 0) };
            today.Click += delegate { picker.Value = DateTime.Today; };

            var btnDaily = new RButton("Daily report", BtnKind.Secondary) { MinimumSize = new Size(150, 36), Margin = new Padding(24, 0, 0, 0) };
            btnDaily.Click += delegate { ExportDailyReport(); };

            var btnMonthly = new RButton("Monthly report", BtnKind.Secondary) { MinimumSize = new Size(160, 36), Margin = new Padding(10, 0, 0, 0) };
            btnMonthly.Click += delegate { ExportMonthlyReport(); };

            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 12, 0, 0) };
            row.Controls.Add(picker);
            row.Controls.Add(today);
            row.Controls.Add(btnDaily);
            row.Controls.Add(btnMonthly);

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

            // Pager
            btnPrev = new RButton("Previous", BtnKind.Secondary) { MinimumSize = new Size(100, 36), Margin = new Padding(0, 0, 10, 0) };
            btnNext = new RButton("Next", BtnKind.Secondary) { MinimumSize = new Size(100, 36), Margin = new Padding(10, 0, 0, 0) };
            lblPage = new Label { AutoSize = true, Font = Theme.Base, ForeColor = Theme.Text, Margin = new Padding(0, 8, 0, 0) };
            btnPrev.Click += delegate { if (page > 0) { page--; LoadDay(); } };
            btnNext.Click += delegate { page++; LoadDay(); };
            var pager = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 10, 0, 0) };
            pager.Controls.Add(btnPrev);
            pager.Controls.Add(lblPage);
            pager.Controls.Add(btnNext);

            t.Controls.Add(Theme.HeadingLabel("Activity"), 0, 0);
            t.Controls.Add(row, 0, 1);
            t.Controls.Add(lblSummary, 0, 2);
            t.Controls.Add(lblMessage, 0, 3);
            t.Controls.Add(list, 0, 4);
            t.Controls.Add(pager, 0, 5);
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
            page = 0;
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
            page = 0;
            picker.Value = DateTime.Today;
            LoadDay();
        }

        // ---------- Paged list ----------
        private void LoadDay()
        {
            const string summarySql = DayCte + @"
                SELECT COUNT(*) FILTER (WHERE action = 'Checkout'),
                       COUNT(*) FILTER (WHERE action = 'Return'),
                       COUNT(DISTINCT copy_id)
                FROM x";

            const string pageSql = DayCte + @"
                SELECT x.action, b.title, cl.first_name || ' ' || cl.last_name, c.barcode, x.note
                FROM x
                JOIN copies c ON c.copy_id = x.copy_id
                JOIN books b ON b.book_code = c.book_code
                JOIN clients cl ON cl.client_code = x.client_code
                ORDER BY x.loan_id DESC, x.action DESC
                LIMIT @lim OFFSET @off";

            try
            {
                list.Items.Clear();
                int outs = 0, returns = 0, books = 0;

                using (var conn = Db.Open())
                {
                    using (var cmd = new NpgsqlCommand(summarySql, conn))
                    {
                        cmd.Parameters.AddWithValue("d", picker.Value.Date);
                        using (var r = cmd.ExecuteReader())
                            if (r.Read())
                            {
                                outs = (int)r.GetInt64(0);
                                returns = (int)r.GetInt64(1);
                                books = (int)r.GetInt64(2);
                            }
                    }

                    totalRows = outs + returns;
                    int pages = Math.Max(1, (totalRows + PageSize - 1) / PageSize);
                    if (page >= pages) page = pages - 1;
                    if (page < 0) page = 0;

                    using (var cmd = new NpgsqlCommand(pageSql, conn))
                    {
                        cmd.Parameters.AddWithValue("d", picker.Value.Date);
                        cmd.Parameters.AddWithValue("lim", PageSize);
                        cmd.Parameters.AddWithValue("off", page * PageSize);
                        using (var r = cmd.ExecuteReader())
                            while (r.Read())
                            {
                                var item = new ListViewItem(r.GetString(0));
                                for (int i = 1; i <= 4; i++) item.SubItems.Add(r.GetString(i));
                                list.Items.Add(item);
                            }
                    }
                }

                lblSummary.Text = books == 0
                    ? "No books circulated on this day"
                    : Count(books, "book") + " circulated: " + Count(outs, "checkout") + ", " + Count(returns, "return");

                UpdatePager();
            }
            catch (Exception ex) { lblSummary.Text = "Could not load activity"; MessageBox.Show(ex.Message, "BookRow"); }
        }

        private void UpdatePager()
        {
            int pages = Math.Max(1, (totalRows + PageSize - 1) / PageSize);
            lblPage.Text = totalRows == 0
                ? "Page 1 of 1"
                : "Page " + (page + 1) + " of " + pages + "   (" + totalRows + (totalRows == 1 ? " entry)" : " entries)");
            btnPrev.Enabled = page > 0;
            btnNext.Enabled = page < pages - 1;
        }

        private static string Count(int n, string word) { return n + " " + word + (n == 1 ? "" : "s"); }

        // ---------- PDF reports ----------
        private void ExportDailyReport()
        {
            var d = picker.Value.Date;
            Export(BuildReport("Daily Activity Report", d.ToString("dddd, MMMM dd, yyyy"), d, d.AddDays(1), false),
                   "BookRow_Daily_" + d.ToString("yyyy-MM-dd"));
        }

        private void ExportMonthlyReport()
        {
            var first = new DateTime(picker.Value.Year, picker.Value.Month, 1);
            Export(BuildReport("Monthly Activity Report", first.ToString("MMMM yyyy"), first, first.AddMonths(1), true),
                   "BookRow_Monthly_" + first.ToString("yyyy-MM"));
        }

        // Builds the report into a temp file, shows it in a modal preview, and only
        // asks where to save when the user clicks "Save PDF" in that preview.
        private void Export(Func<ReportData> build, string fileName)
        {
            string tmp = Path.Combine(Path.GetTempPath(), fileName + "_" + Guid.NewGuid().ToString("N") + ".pdf");
            try
            {
                ReportPdf.Save(build(), tmp);
                using (var dlg = new PdfPreviewDialog(tmp, fileName + ".pdf"))
                    dlg.ShowDialog(this);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "BookRow"); }
            finally
            {
                try { File.Delete(tmp); } catch { }   // temp copy is no longer needed
            }
        }

        private static NpgsqlCommand Cmd(NpgsqlConnection conn, string sql, DateTime start, DateTime endExclusive)
        {
            var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("s", start.Date);
            cmd.Parameters.AddWithValue("e", endExclusive.Date);
            return cmd;
        }

        private static string Php(decimal v) { return "PHP " + v.ToString("N2"); }
        private static string Trunc(string s, int n) { return s.Length <= n ? s : s.Substring(0, n - 3) + "..."; }

        // Gathers the report for the range [start, endExclusive). Works for one day or a whole month.
        private static Func<ReportData> BuildReport(string title, string period, DateTime start, DateTime endExclusive, bool monthly)
        {
            return delegate { return Gather(title, period, start, endExclusive, monthly); };
        }

        private static ReportData Gather(string title, string period, DateTime start, DateTime endExclusive, bool monthly)
        {
            const string loanSql = @"
                SELECT COUNT(*) FILTER (WHERE date_borrowed >= CAST(@s AS date) AND date_borrowed < CAST(@e AS date)),
                       COUNT(*) FILTER (WHERE date_returned >= CAST(@s AS date) AND date_returned < CAST(@e AS date)),
                       COUNT(*) FILTER (WHERE date_returned >= CAST(@s AS date) AND date_returned < CAST(@e AS date)
                                          AND date_returned > due_date),
                       COUNT(DISTINCT copy_id) FILTER (WHERE (date_borrowed >= CAST(@s AS date) AND date_borrowed < CAST(@e AS date))
                                                          OR (date_returned >= CAST(@s AS date) AND date_returned < CAST(@e AS date)))
                FROM loans";

            const string pendingSql = @"
                SELECT COUNT(*), COALESCE(SUM(payment_amount), 0)
                FROM payments
                WHERE status = 'pending' AND date_created >= CAST(@s AS date) AND date_created < CAST(@e AS date)";

            const string paidSql = @"
                SELECT payment_type, COUNT(*), COALESCE(SUM(COALESCE(total_paid, payment_amount)), 0),
                       COALESCE(SUM(vat_amount), 0), COALESCE(SUM(discount_amount), 0)
                FROM payments
                WHERE status = 'paid' AND date_paid >= CAST(@s AS date) AND date_paid < CAST(@e AS date)
                GROUP BY payment_type ORDER BY payment_type";

            const string clientsSql = @"
                SELECT COUNT(*) FROM clients
                WHERE date_subscribed >= CAST(@s AS date) AND date_subscribed < CAST(@e AS date)";

            const string breakdownSql = @"
                SELECT CAST(@s AS date) + n,
                       (SELECT COUNT(*) FROM loans WHERE date_borrowed = CAST(@s AS date) + n),
                       (SELECT COUNT(*) FROM loans WHERE date_returned = CAST(@s AS date) + n),
                       (SELECT COALESCE(SUM(COALESCE(total_paid, payment_amount)), 0)
                        FROM payments WHERE status = 'paid' AND date_paid = CAST(@s AS date) + n)
                FROM generate_series(0, CAST(@e AS date) - CAST(@s AS date) - 1) AS n
                ORDER BY n";

            const string topBooksSql = @"
                SELECT b.title, COUNT(*)
                FROM loans l
                JOIN copies c ON c.copy_id = l.copy_id
                JOIN books b ON b.book_code = c.book_code
                WHERE l.date_borrowed >= CAST(@s AS date) AND l.date_borrowed < CAST(@e AS date)
                GROUP BY b.title ORDER BY COUNT(*) DESC, b.title LIMIT 5";

            var rep = new ReportData
            {
                Title = title,
                Period = period,
                Generated = DateTime.Now.ToString("ddd, MMM dd, yyyy h:mm tt")
            };

            using (var conn = Db.Open())
            {
                long outs = 0, returns = 0, late = 0, books = 0;
                using (var cmd = Cmd(conn, loanSql, start, endExclusive))
                using (var r = cmd.ExecuteReader())
                    if (r.Read()) { outs = r.GetInt64(0); returns = r.GetInt64(1); late = r.GetInt64(2); books = r.GetInt64(3); }

                long newClients;
                using (var cmd = Cmd(conn, clientsSql, start, endExclusive))
                    newClients = Convert.ToInt64(cmd.ExecuteScalar());

                // Payments collected
                var pay = new ReportSection { Heading = "Payments collected", Note = "No payments collected in this period." };
                decimal grand = 0, vat = 0, disc = 0;
                using (var cmd = Cmd(conn, paidSql, start, endExclusive))
                using (var r = cmd.ExecuteReader())
                    while (r.Read())
                    {
                        string type = r.GetString(0);
                        type = char.ToUpper(type[0]) + type.Substring(1);
                        decimal amt = r.GetDecimal(2);
                        pay.Rows.Add(new[] { type + " (" + r.GetInt64(1) + ")", Php(amt) });
                        grand += amt; vat += r.GetDecimal(3); disc += r.GetDecimal(4);
                    }
                if (pay.Rows.Count > 0)
                {
                    pay.Rows.Add(new[] { "Total collected", Php(grand) });
                    pay.BoldRows.Add(pay.Rows.Count - 1);
                    pay.Rows.Add(new[] { "  of which VAT", Php(vat) });
                    pay.Rows.Add(new[] { "  discounts given", Php(disc) });
                }

                long pendCount = 0; decimal pendAmt = 0;
                using (var cmd = Cmd(conn, pendingSql, start, endExclusive))
                using (var r = cmd.ExecuteReader())
                    if (r.Read()) { pendCount = r.GetInt64(0); pendAmt = r.GetDecimal(1); }

                // Page-1 tiles
                rep.Highlights.Add(new[] { "CHECKOUTS", outs.ToString() });
                rep.Highlights.Add(new[] { "RETURNS", returns.ToString() });
                rep.Highlights.Add(new[] { "LATE RETURNS", late.ToString() });
                rep.Highlights.Add(new[] { "COLLECTED", Php(grand) });

                var circ = new ReportSection { Heading = "Circulation" };
                circ.Rows.Add(new[] { "Checkouts", outs.ToString() });
                circ.Rows.Add(new[] { "Returns", returns.ToString() });
                circ.Rows.Add(new[] { "Late returns", late.ToString() });
                circ.Rows.Add(new[] { "Unique copies circulated", books.ToString() });
                rep.Sections.Add(circ);

                var cl = new ReportSection { Heading = "Clients" };
                cl.Rows.Add(new[] { "New subscribers", newClients.ToString() });
                rep.Sections.Add(cl);

                rep.Sections.Add(pay);

                var pend = new ReportSection { Heading = "Unpaid fines (created in this period, still pending)" };
                pend.Rows.Add(new[] { "Pending payments", pendCount.ToString() });
                pend.Rows.Add(new[] { "Pending amount", Php(pendAmt) });
                rep.Sections.Add(pend);

                if (monthly)
                {
                    var top = new ReportSection
                    {
                        Heading = "Most borrowed books",
                        Header = new[] { "#", "Title", "Checkouts" },
                        Widths = new[] { 0.08, 0.72, 0.20 },
                        Align = "LLR",
                        Note = "No checkouts this month."
                    };
                    int rank = 1;
                    using (var cmd = Cmd(conn, topBooksSql, start, endExclusive))
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                            top.Rows.Add(new[] { (rank++).ToString(), Trunc(r.GetString(0), 60), r.GetInt64(1).ToString() });
                    rep.Sections.Add(top);

                    var days = new ReportSection
                    {
                        Heading = "Daily breakdown (days with activity)",
                        Header = new[] { "Date", "Checkouts", "Returns", "Collected" },
                        Widths = new[] { 0.34, 0.20, 0.20, 0.26 },
                        Align = "LRRR",
                        Note = "No activity this month."
                    };
                    using (var cmd = Cmd(conn, breakdownSql, start, endExclusive))
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                        {
                            long o = r.GetInt64(1), i = r.GetInt64(2);
                            decimal c = r.GetDecimal(3);
                            if (o == 0 && i == 0 && c == 0) continue;
                            days.Rows.Add(new[] { r.GetDateTime(0).ToString("ddd, MMM dd"), o.ToString(), i.ToString(), Php(c) });
                        }
                    rep.Sections.Add(days);
                }
            }
            return rep;
        }
    }
}