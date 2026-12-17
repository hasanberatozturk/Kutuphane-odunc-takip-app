namespace KutuphaneTakip.Models;

public record LoanDates(DateTime BorrowedAt, DateTime DueAt, bool IsExtended, DateTime? ReturnedAt);