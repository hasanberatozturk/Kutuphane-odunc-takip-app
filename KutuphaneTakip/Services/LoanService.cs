using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using KutuphaneTakip.Data;
using KutuphaneTakip.Models;

namespace KutuphaneTakip.Services;

/// <summary>Bir işlemin sonucu: başarılı mı, kullanıcıya gösterilecek mesaj ve varsa kayıt bilgisi.</summary>
public sealed record LoanResult(bool Succeeded, string Message, string? Code = null, DateTime? DueAt = null)
{
    public static LoanResult Fail(string message) => new(false, message);
}

/// <summary>Üyenin ekranında gösterilen ödünç kaydı.</summary>
public sealed record LoanInfo(string Code, int BookId, string BookTitle, string BookAuthor, LoanDates Dates, LoanState State);

/// <summary>
/// Ödünç alma, uzatma ve iade. Bütün iş kuralları ve yetki denetimi burada yapılır;
/// arayüzde bir düğmeyi gizlemek bu denetimlerin yerini tutmaz.
/// Kullanıcı kimliği her zaman oturumdaki ClaimsPrincipal'dan okunur, formdan veya adresten alınmaz.
/// </summary>
public class LoanService(IDbContextFactory<ApplicationDbContext> dbFactory, TimeProvider time)
{
    private const string NotMemberMessage = "Bu işlem için üye hesabıyla giriş yapmalısınız.";
    private const string NotStaffMessage = "Bu işlem için görevli yetkisi gerekir.";
    private const string LoanNotFoundMessage = "Kayıt bulunamadı.";
    private const string AlreadyBorrowedMessage = "Bu kitabın iade etmediğiniz bir kaydı zaten var.";

    // Kayıt kodunda karışabilecek karakterler (0/O, 1/I) yok.
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public async Task<LoanResult> BorrowAsync(ClaimsPrincipal user, int bookId)
    {
        var memberId = GetUserId(user, AppRoles.Uye);
        if (memberId is null)
        {
            return LoanResult.Fail(NotMemberMessage);
        }

        await using var db = await dbFactory.CreateDbContextAsync();

        // Kontrol ve kayıt tek transaction içinde. SQLite'ta bu transaction yazma kilidini baştan alır (BEGIN IMMEDIATE):
        // aynı anda gelen ikinci istek birincinin bitmesini bekler ve güncel kopya sayısını okur.
        // Böylece iki üye aynı son kopyayı aynı anda alamaz.
        await using var transaction = await db.Database.BeginTransactionAsync();

        var book = await db.Books
            .Where(b => b.Id == bookId)
            .Select(b => new
            {
                b.TotalCopies,
                ActiveLoans = b.Loans.Count(l => l.ReturnedAt == null),
                AlreadyBorrowed = b.Loans.Any(l => l.ReturnedAt == null && l.MemberId == memberId),
            })
            .FirstOrDefaultAsync();

        if (book is null)
        {
            return LoanResult.Fail("Kitap bulunamadı.");
        }
        if (book.AlreadyBorrowed)
        {
            return LoanResult.Fail(AlreadyBorrowedMessage);
        }
        if (book.TotalCopies - book.ActiveLoans <= 0)
        {
            return LoanResult.Fail("Bu kitabın şu anda müsait kopyası yok.");
        }

        var now = UtcNow();
        var loan = new Loan
        {
            Code = await CreateUniqueCodeAsync(db),
            BookId = bookId,
            MemberId = memberId,
            BorrowedAt = now,
            DueAt = now.AddDays(LoanRules.LoanPeriodDays),
        };
        db.Loans.Add(loan);

        try
        {
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteErrorCode: 19 })
        {
            // 19 = SQLITE_CONSTRAINT. Veritabanındaki benzersiz indeks son güvencedir:
            // yukarıdaki kontrol bir şekilde atlansa bile aynı kitaba ikinci açık kayıt oluşmaz.
            return LoanResult.Fail(AlreadyBorrowedMessage);
        }

        return new LoanResult(true, $"Kitap ödünç alındı. Kayıt kodu: {loan.Code}", loan.Code, loan.DueAt);
    }

    public async Task<LoanResult> ExtendAsync(ClaimsPrincipal user, string code)
    {
        var memberId = GetUserId(user, AppRoles.Uye);
        if (memberId is null)
        {
            return LoanResult.Fail(NotMemberMessage);
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var now = UtcNow();

        // Yalnızca kendi kaydı: başkasının kodu verilse bile "bulunamadı" denir, kaydın varlığı bile açıklanmaz.
        var loan = await db.Loans.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Code == code && l.MemberId == memberId);
        if (loan is null)
        {
            return LoanResult.Fail(LoanNotFoundMessage);
        }

        var error = LoanRules.GetExtensionError(ToDates(loan), now);
        if (error is not null)
        {
            return LoanResult.Fail(error);
        }

        // Koşullu güncelleme: koşullar SQL'in WHERE kısmında tekrar denetlenir. İki sekmeden aynı anda
        // "Uzat"a basılsa bile yalnızca biri satırı günceller, diğeri 0 satır etkiler.
        var newDueAt = loan.DueAt.AddDays(LoanRules.ExtensionDays);
        var updated = await db.Loans
            .Where(l => l.Id == loan.Id && l.MemberId == memberId
                        && l.ReturnedAt == null && !l.IsExtended && l.DueAt >= now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(l => l.DueAt, newDueAt)
                .SetProperty(l => l.IsExtended, true)
                .SetProperty(l => l.ExtendedAt, now));

        return updated == 1
            ? new LoanResult(true, $"Teslim tarihi {LoanRules.ExtensionDays} gün uzatıldı.", loan.Code, newDueAt)
            : LoanResult.Fail("Kayıt bu sırada değişti; sayfayı yenileyip tekrar deneyin.");
    }

    public async Task<LoanResult> ReturnAsync(ClaimsPrincipal user, string code)
    {
        if (GetUserId(user, AppRoles.Gorevli) is null)
        {
            return LoanResult.Fail(NotStaffMessage);
        }

        await using var db = await dbFactory.CreateDbContextAsync();

        // Koşullu güncelleme: yalnızca henüz iade edilmemiş kayıt güncellenir.
        // Aynı kayıt ikinci kez iade edilirse 0 satır etkilenir; kopya sayısı değişmez.
        var updated = await db.Loans
            .Where(l => l.Code == code && l.ReturnedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.ReturnedAt, UtcNow()));

        if (updated == 1)
        {
            return new LoanResult(true, "İade alındı. Kitabın bir kopyası yeniden müsait.", code);
        }

        var exists = await db.Loans.AnyAsync(l => l.Code == code);
        return LoanResult.Fail(exists
            ? "Bu kayıt zaten iade edilmiş; değişiklik yapılmadı."
            : LoanNotFoundMessage);
    }

    /// <summary>Üyenin kendi kayıtları, en yeni önce. Üye değilse boş liste.</summary>
    public async Task<List<LoanInfo>> GetMyLoansAsync(ClaimsPrincipal user)
    {
        var memberId = GetUserId(user, AppRoles.Uye);
        if (memberId is null)
        {
            return [];
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var loans = await db.Loans.AsNoTracking()
            .Include(l => l.Book)
            .Where(l => l.MemberId == memberId)
            .OrderByDescending(l => l.BorrowedAt)
            .ToListAsync();

        var now = UtcNow();
        return loans.Select(l => ToInfo(l, now)).ToList();
    }

    /// <summary>Tek kayıt, yalnızca sahibine. Başkasının kaydıysa null döner.</summary>
    public async Task<LoanInfo?> GetMyLoanAsync(ClaimsPrincipal user, string code)
    {
        var memberId = GetUserId(user, AppRoles.Uye);
        if (memberId is null)
        {
            return null;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var loan = await db.Loans.AsNoTracking()
            .Include(l => l.Book)
            .FirstOrDefaultAsync(l => l.Code == code && l.MemberId == memberId);

        return loan is null ? null : ToInfo(loan, UtcNow());
    }

    // Kullanıcı oturum açmış ve istenen roldeyse kimliğini döndürür, değilse null.
    private static string? GetUserId(ClaimsPrincipal user, string role) =>
        user.Identity?.IsAuthenticated == true && user.IsInRole(role)
            ? user.FindFirstValue(ClaimTypes.NameIdentifier)
            : null;

    private DateTime UtcNow() => time.GetUtcNow().UtcDateTime;

    private static LoanDates ToDates(Loan loan) => new(loan.BorrowedAt, loan.DueAt, loan.IsExtended, loan.ReturnedAt);

    private static LoanInfo ToInfo(Loan loan, DateTime now)
    {
        var dates = ToDates(loan);
        return new LoanInfo(loan.Code, loan.BookId, loan.Book!.Title, loan.Book.Author, dates, LoanRules.GetState(dates, now));
    }

    private static async Task<string> CreateUniqueCodeAsync(ApplicationDbContext db)
    {
        // 32 karakterli alfabeden 8 karakter: yaklaşık 1 trilyon olasılık. Yine de çakışma kontrol edilir.
        while (true)
        {
            var code = RandomNumberGenerator.GetString(CodeAlphabet, 8);
            if (!await db.Loans.AnyAsync(l => l.Code == code))
            {
                return code;
            }
        }
    }
}