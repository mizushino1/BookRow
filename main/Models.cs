using System;

namespace main
{
    public class Client
    {
        public string ClientCode { get; set; }
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Status { get; set; }
        public string Gender { get; set; }
        public string ContactNumber { get; set; }
        public string Email { get; set; }
        public DateTime DateSubscribed { get; set; }
        public DateTime ExpirationDate { get; set; }
        public DateTime? Birthdate { get; set; }
        public string ClientType { get; set; }     // regular, student or pwd (senior citizens are worked out from the birthdate)

        public string FullName { get { return FirstName + " " + LastName; } }
        // "Dela Cruz, Juan" — how the name is shown on the client card
        public string CardName { get { return LastName + ", " + FirstName; } }
        public bool IsSubscriptionValid { get { return Status == "active" && ExpirationDate.Date >= DateTime.Today; } }
        public bool IsSenior { get { return PaymentCalc.IsSenior(Birthdate); } }
    }

    public class BookSearchFilter
    {
        public string Keyword { get; set; }       // title, subtitle, publisher, author, book_code
        public string GenreCode { get; set; }
        public string Language { get; set; }
        public int? PublishedYear { get; set; }
        public bool AvailableOnly { get; set; }
    }

    public class OperationResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public DateTime? DueDate { get; set; }
        public decimal FineAmount { get; set; }
        public int PaymentId { get; set; }          // set when a return created a fine that still has to be paid

        public static OperationResult Ok(string msg) { return new OperationResult { Success = true, Message = msg }; }
        public static OperationResult Fail(string msg) { return new OperationResult { Success = false, Message = msg }; }
    }

    public class Book
    {
        public string Code { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string Publisher { get; set; }
        public int? PublishedYear { get; set; }
        public string Edition { get; set; }
        public string Language { get; set; }
    }
}