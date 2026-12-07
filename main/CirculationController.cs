using System;
using Npgsql;

namespace main
{
    // Mirrors the sequence diagrams: Circulation Page -> Circulation Controller -> Database
    public class CirculationController
    {
        public const int LoanDays = 7;
        public const decimal FinePerDay = 5.00m;   // adjust to your library's policy

        private readonly ClientService _clients = new ClientService();

        // validateBorrower(id)
        public OperationResult ValidateBorrower(string clientCode, out Client client)
        {
            client = _clients.FindByCode(clientCode);
            if (client == null) return OperationResult.Fail("Not a subscriber yet. Please register first.");
            if (!client.IsSubscriptionValid)
                return OperationResult.Fail("Subscription is " + client.Status + " / expired on " + client.ExpirationDate.ToShortDateString() + ". Renew first.");
            return OperationResult.Ok("Eligible: " + client.FullName);
        }

        // checkoutBook(barcode)
        public OperationResult CheckoutBook(string clientCode, string barcode, int accountId)
        {
            Client client;
            var v = ValidateBorrower(clientCode, out client);
            if (!v.Success) return OperationResult.Fail(v.Message);   // alt: [Not eligible]

            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                // checkAvailability() - row lock so two librarians can't lend the same copy
                int copyId; string status;
                using (var cmd = new NpgsqlCommand("SELECT copy_id, status FROM copies WHERE barcode = @b FOR UPDATE", conn, tx))
                {
                    cmd.Parameters.AddWithValue("b", barcode);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (!r.Read()) return OperationResult.Fail("Barcode not found.");
                        copyId = r.GetInt32(0);
                        status = r.GetString(1);
                    }
                }
                if (status != "available") return OperationResult.Fail("Book is not available (status: " + status + ").");

                // Block borrowers with unpaid fines
                using (var cmd = new NpgsqlCommand(
                    @"SELECT COALESCE(SUM(p.payment_amount),0) FROM payments p JOIN loans l ON l.loan_id = p.loan_id
                      WHERE l.client_code = @c AND p.status = 'pending'", conn, tx))
                {
                    cmd.Parameters.AddWithValue("c", clientCode);
                    var unpaid = Convert.ToDecimal(cmd.ExecuteScalar());
                    if (unpaid > 0) return OperationResult.Fail("Borrower has unpaid fees and fines: " + unpaid.ToString("N2"));
                }

                // saveLoan(dueDate)
                var due = DateTime.Today.AddDays(LoanDays);
                using (var cmd = new NpgsqlCommand(
                    @"INSERT INTO loans (copy_id, client_code, account_id, date_borrowed, due_date, status)
                      VALUES (@copy, @client, @acc, CURRENT_DATE, @due, 'active')", conn, tx))
                {
                    cmd.Parameters.AddWithValue("copy", copyId);
                    cmd.Parameters.AddWithValue("client", clientCode);
                    cmd.Parameters.AddWithValue("acc", accountId);
                    cmd.Parameters.AddWithValue("due", due);
                    cmd.ExecuteNonQuery();
                }
                using (var cmd = new NpgsqlCommand("UPDATE copies SET status = 'borrowed' WHERE copy_id = @id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("id", copyId);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();

                var ok = OperationResult.Ok("Checkout successful. Due date: " + due.ToString("MMM dd, yyyy"));
                ok.DueDate = due;
                return ok;
            }
        }

        // returnBook(barcode)
        public OperationResult ReturnBook(string barcode, int accountId)
        {
            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                // findActiveLoan()
                int loanId, copyId; DateTime due;
                using (var cmd = new NpgsqlCommand(
                    @"SELECT l.loan_id, l.copy_id, l.due_date FROM loans l JOIN copies c ON c.copy_id = l.copy_id
                      WHERE c.barcode = @b AND l.date_returned IS NULL FOR UPDATE OF l", conn, tx))
                {
                    cmd.Parameters.AddWithValue("b", barcode);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (!r.Read()) return OperationResult.Fail("No active loan found for this barcode.");
                        loanId = r.GetInt32(0); copyId = r.GetInt32(1); due = r.GetDateTime(2);
                    }
                }

                // checkIfOverdue() -> computeFine() -> saveFine(amount)
                decimal fine = ComputeFine(due, DateTime.Today);
                // Every return is charged the standard borrowing fee, plus the overdue fine when it is late.
                // Stored as 'pending'; the librarian collects it (with discount and VAT) on the payment screen.
                decimal fee = PaymentCalc.BorrowFee;
                int paymentId;
                using (var cmd = new NpgsqlCommand(
                    @"INSERT INTO payments (loan_id, account_id, payment_amount, fine_amount, borrow_fee, status)
                      VALUES (@l, @a, @amt, @fine, @fee, 'pending') RETURNING payment_id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("l", loanId);
                    cmd.Parameters.AddWithValue("a", accountId);
                    cmd.Parameters.AddWithValue("amt", fee + fine);
                    cmd.Parameters.AddWithValue("fine", fine);
                    cmd.Parameters.AddWithValue("fee", fee);
                    paymentId = Convert.ToInt32(cmd.ExecuteScalar());
                }

                // closeLoan(barcode)
                using (var cmd = new NpgsqlCommand("UPDATE loans SET date_returned = CURRENT_DATE, status = 'returned' WHERE loan_id = @id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("id", loanId);
                    cmd.ExecuteNonQuery();
                }
                using (var cmd = new NpgsqlCommand("UPDATE copies SET status = 'available' WHERE copy_id = @id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("id", copyId);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();

                var res = OperationResult.Ok(fine > 0
                    ? "Returned LATE. Fine " + fine.ToString("N2") + " + borrowing fee " + fee.ToString("N2") + " (payment pending)"
                    : "Returned. Borrowing fee " + fee.ToString("N2") + " (payment pending)");
                res.FineAmount = fine;
                res.PaymentId = paymentId;
                return res;
            }
        }

        public static decimal ComputeFine(DateTime dueDate, DateTime returnedOn)
        {
            int daysLate = (returnedOn.Date - dueDate.Date).Days;
            return daysLate > 0 ? daysLate * FinePerDay : 0m;
        }
    }
}