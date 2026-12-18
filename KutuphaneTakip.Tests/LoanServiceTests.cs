using KutuphaneTakip.Services;

namespace KutuphaneTakip.Tests;

public class LoanServiceTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2026, 1, 5, 9, 0, 0, TimeSpan.Zero);

    private TestDatabase database = default!;
    private readonly TestClock clock = new(Start);
    private LoanService service = default!;

    public async Task InitializeAsync()
    {
        database = await TestDatabase.CreateAsync();
        service = new LoanService(database.Factory, clock);
    }

    public async Task DisposeAsync() => await database.DisposeAsync();

    // ---------- Ödünç alma ----------

    [Fact]
    public async Task Borrow_SetsDueDateFourteenDaysLater()
    {
        var bookId = await database.AddBookAsync("Kitap", totalCopies: 2);

        var result = await service.BorrowAsync(Users.MemberPrincipal(Users.Member1), bookId);

        Assert.True(result.Succeeded, result.Message);
        var loan = await database.GetLoanAsync(result.Code!);
        Assert.Equal(Start.UtcDateTime, loan.BorrowedAt);
        Assert.Equal(Start.UtcDateTime.AddDays(14), loan.DueAt);
        Assert.Equal(Users.Member1, loan.MemberId);
        Assert.False(loan.IsExtended);
    }

    [Fact]
    public async Task Borrow_SameBookTwice_IsRejected()
    {
        var bookId = await database.AddBookAsync("Kitap", totalCopies: 3);
        var member = Users.MemberPrincipal(Users.Member1);

        await service.BorrowAsync(member, bookId);
        var second = await service.BorrowAsync(member, bookId);

        Assert.False(second.Succeeded);
        Assert.Contains("iade etmediğiniz", second.Message);
        Assert.Equal(1, await database.CountActiveLoansAsync(bookId));
    }

    [Fact]
    public async Task Borrow_ByStaffOrAnonymous_IsRejected()
    {
        var bookId = await database.AddBookAsync("Kitap", totalCopies: 2);

        var byStaff = await service.BorrowAsync(Users.StaffPrincipal(), bookId);
        var byAnonymous = await service.BorrowAsync(Users.Anonymous(), bookId);

        Assert.False(byStaff.Succeeded);
        Assert.False(byAnonymous.Succeeded);
        Assert.Equal(0, await database.CountActiveLoansAsync(bookId));
    }

    [Fact]
    public async Task Borrow_LastCopyRequestedConcurrently_OnlyOneSucceeds()
    {
        var bookId = await database.AddBookAsync("Son Kopya", totalCopies: 1);
        string[] members = [Users.Member1, Users.Member2, Users.Member3];

        // Üç üye aynı anda, ayrı iş parçacıklarında aynı son kopyayı ister.
        var results = await Task.WhenAll(members.Select(id =>
            Task.Run(() => service.BorrowAsync(Users.MemberPrincipal(id), bookId))));

        Assert.Single(results, r => r.Succeeded);
        Assert.All(results.Where(r => !r.Succeeded), r => Assert.Contains("müsait kopyası yok", r.Message));
        Assert.Equal(1, await database.CountActiveLoansAsync(bookId)); // kullanılabilir sayı 1 - 1 = 0, eksiye inmez
    }

    // ---------- Uzatma ----------

    [Fact]
    public async Task Extend_AddsSevenDaysOnlyOnce()
    {
        var code = await BorrowAsync(Users.Member1);
        var member = Users.MemberPrincipal(Users.Member1);

        var first = await service.ExtendAsync(member, code);
        var second = await service.ExtendAsync(member, code);

        Assert.True(first.Succeeded, first.Message);
        Assert.False(second.Succeeded);
        Assert.Contains("ikinci kez", second.Message);

        var loan = await database.GetLoanAsync(code);
        Assert.Equal(Start.UtcDateTime.AddDays(14 + 7), loan.DueAt);
        Assert.True(loan.IsExtended);
        Assert.Equal(Start.UtcDateTime, loan.ExtendedAt);
    }

    [Fact]
    public async Task Extend_RequestedConcurrently_AddsSevenDaysOnce()
    {
        var code = await BorrowAsync(Users.Member1);
        var member = Users.MemberPrincipal(Users.Member1);

        // İki sekmeden aynı anda "Uzat".
        var results = await Task.WhenAll(
            Task.Run(() => service.ExtendAsync(member, code)),
            Task.Run(() => service.ExtendAsync(member, code)));

        Assert.Single(results, r => r.Succeeded);
        Assert.Equal(Start.UtcDateTime.AddDays(21), (await database.GetLoanAsync(code)).DueAt);
    }

    [Fact]
    public async Task Extend_OverdueLoan_IsRejected()
    {
        var code = await BorrowAsync(Users.Member1);
        clock.Advance(TimeSpan.FromDays(15)); // teslim tarihi bir gün önce geçti

        var result = await service.ExtendAsync(Users.MemberPrincipal(Users.Member1), code);

        Assert.False(result.Succeeded);
        Assert.Contains("geçmiş", result.Message);
        Assert.False((await database.GetLoanAsync(code)).IsExtended);
    }

    [Fact]
    public async Task Extend_ReturnedLoan_IsRejected()
    {
        var code = await BorrowAsync(Users.Member1);
        await service.ReturnAsync(Users.StaffPrincipal(), code);

        var result = await service.ExtendAsync(Users.MemberPrincipal(Users.Member1), code);

        Assert.False(result.Succeeded);
        Assert.Contains("İade edilmiş", result.Message);
    }

    // ---------- Başka üyenin kaydı ----------

    [Fact]
    public async Task OtherMembersLoan_CannotBeReadOrExtended()
    {
        var code = await BorrowAsync(Users.Member1);
        var before = await database.GetLoanAsync(code);
        var otherMember = Users.MemberPrincipal(Users.Member2);

        var read = await service.GetMyLoanAsync(otherMember, code);
        var extend = await service.ExtendAsync(otherMember, code);
        var list = await service.GetMyLoansAsync(otherMember);

        Assert.Null(read);
        Assert.False(extend.Succeeded);
        Assert.Equal("Kayıt bulunamadı.", extend.Message);
        Assert.Empty(list);
        Assert.Equivalent(before, await database.GetLoanAsync(code)); // kayıt değişmedi
    }

    [Fact]
    public async Task OwnLoan_CanBeRead()
    {
        var code = await BorrowAsync(Users.Member1);

        var loan = await service.GetMyLoanAsync(Users.MemberPrincipal(Users.Member1), code);

        Assert.NotNull(loan);
        Assert.Equal(LoanState.Active, loan.State);
        Assert.Equal("Kitap", loan.BookTitle);
    }

    // ---------- İade ----------

    [Fact]
    public async Task Return_Twice_ChangesStockOnlyOnce()
    {
        var bookId = await database.AddBookAsync("Kitap", totalCopies: 1);
        var code = (await service.BorrowAsync(Users.MemberPrincipal(Users.Member1), bookId)).Code!;
        var staff = Users.StaffPrincipal();

        var first = await service.ReturnAsync(staff, code);
        var returnedAt = (await database.GetLoanAsync(code)).ReturnedAt;
        clock.Advance(TimeSpan.FromHours(1));
        var second = await service.ReturnAsync(staff, code);

        Assert.True(first.Succeeded, first.Message);
        Assert.False(second.Succeeded);
        Assert.Contains("zaten iade", second.Message);
        Assert.Equal(0, await database.CountActiveLoansAsync(bookId));
        Assert.Equal(returnedAt, (await database.GetLoanAsync(code)).ReturnedAt); // ilk iade tarihi korunur
    }

    [Fact]
    public async Task Return_MakesCopyAvailableAgain()
    {
        var bookId = await database.AddBookAsync("Kitap", totalCopies: 1);
        var code = (await service.BorrowAsync(Users.MemberPrincipal(Users.Member1), bookId)).Code!;

        var beforeReturn = await service.BorrowAsync(Users.MemberPrincipal(Users.Member2), bookId);
        await service.ReturnAsync(Users.StaffPrincipal(), code);
        var afterReturn = await service.BorrowAsync(Users.MemberPrincipal(Users.Member2), bookId);

        Assert.False(beforeReturn.Succeeded);
        Assert.True(afterReturn.Succeeded, afterReturn.Message);
    }

    [Fact]
    public async Task Return_ByMember_IsRejected()
    {
        var code = await BorrowAsync(Users.Member1);

        var result = await service.ReturnAsync(Users.MemberPrincipal(Users.Member1), code);

        Assert.False(result.Succeeded);
        Assert.Null((await database.GetLoanAsync(code)).ReturnedAt);
    }

    private async Task<string> BorrowAsync(string memberId)
    {
        var bookId = await database.AddBookAsync("Kitap", totalCopies: 2);
        var result = await service.BorrowAsync(Users.MemberPrincipal(memberId), bookId);
        Assert.True(result.Succeeded, result.Message);
        return result.Code!;
    }
}