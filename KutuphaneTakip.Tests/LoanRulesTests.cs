using KutuphaneTakip.Models;
using KutuphaneTakip.Services;

namespace KutuphaneTakip.Tests;

public class LoanRulesTests
{
    private static readonly DateTime Borrowed = new(2026, 1, 5, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Due = Borrowed.AddDays(14);

    [Fact]
    public void ReturnedLoan_IsReturned_EvenAfterDueDate()
    {
        var dates = new LoanDates(Borrowed, Due, IsExtended: false, ReturnedAt: Borrowed.AddDays(3));

        Assert.Equal(LoanState.Returned, LoanRules.GetState(dates, Due.AddDays(30)));
    }

    [Fact]
    public void OpenLoan_IsActiveUntilDueDate_ThenOverdue()
    {
        var dates = new LoanDates(Borrowed, Due, IsExtended: false, ReturnedAt: null);

        Assert.Equal(LoanState.Active, LoanRules.GetState(dates, Due));               // tam teslim anı: henüz gecikmedi
        Assert.Equal(LoanState.Overdue, LoanRules.GetState(dates, Due.AddSeconds(1)));
    }

    [Fact]
    public void ExtensionError_ExplainsEachRejectedCase()
    {
        var open = new LoanDates(Borrowed, Due, IsExtended: false, ReturnedAt: null);

        Assert.Null(LoanRules.GetExtensionError(open, Borrowed.AddDays(1)));
        Assert.Contains("ikinci kez", LoanRules.GetExtensionError(open with { IsExtended = true }, Borrowed.AddDays(1)));
        Assert.Contains("geçmiş", LoanRules.GetExtensionError(open, Due.AddDays(1)));
        Assert.Contains("İade edilmiş", LoanRules.GetExtensionError(open with { ReturnedAt = Borrowed }, Borrowed.AddDays(1)));
    }
}