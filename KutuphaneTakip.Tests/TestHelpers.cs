using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using KutuphaneTakip.Data;
using KutuphaneTakip.Models;

namespace KutuphaneTakip.Tests;

/// <summary>
/// Her test için geçici klasörde ayrı bir SQLite dosyası. Bellek içi veritabanı yerine gerçek dosya
/// kullanılır: transaction kilidi, filtreli benzersiz indeks ve check constraint uygulamadaki gibi çalışır.
/// </summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"kutuphane-test-{Guid.NewGuid():N}.db");
    private readonly ServiceProvider provider;

    public IDbContextFactory<ApplicationDbContext> Factory { get; }

    private TestDatabase()
    {
        // DbContext uygulamadaki gibi kurulur. Identity ayarı (SchemaVersion) modelin parçasıdır:
        // Program.cs'teki ile aynı olmazsa model migration'la uyuşmaz ve MigrateAsync hata verir.
        var services = new ServiceCollection();
        services.AddDbContextFactory<ApplicationDbContext>(options => options.UseSqlite($"DataSource={path}"));
        services.AddIdentityCore<ApplicationUser>(options => options.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .AddEntityFrameworkStores<ApplicationDbContext>();

        provider = services.BuildServiceProvider();
        Factory = provider.GetRequiredService<IDbContextFactory<ApplicationDbContext>>();
    }

    /// <summary>Migration'larla şemayı kurar ve örnek kullanıcıları ekler.</summary>
    public static async Task<TestDatabase> CreateAsync()
    {
        var database = new TestDatabase();
        await using var db = database.Factory.CreateDbContext();
        await db.Database.MigrateAsync();

        db.Users.AddRange(
            NewUser(Users.Member1),
            NewUser(Users.Member2),
            NewUser(Users.Member3),
            NewUser(Users.Staff));
        db.Categories.Add(new Category { Id = 1, Name = "Test Kategorisi" });
        await db.SaveChangesAsync();

        return database;
    }

    public async Task<int> AddBookAsync(string title, int totalCopies)
    {
        await using var db = Factory.CreateDbContext();
        var book = new Book { Title = title, Author = "Test Yazar", CategoryId = 1, PublishYear = 2000, TotalCopies = totalCopies };
        db.Books.Add(book);
        await db.SaveChangesAsync();
        return book.Id;
    }

    public async Task<int> CountActiveLoansAsync(int bookId)
    {
        await using var db = Factory.CreateDbContext();
        return await db.Loans.CountAsync(l => l.BookId == bookId && l.ReturnedAt == null);
    }

    public async Task<Loan> GetLoanAsync(string code)
    {
        await using var db = Factory.CreateDbContext();
        return await db.Loans.AsNoTracking().SingleAsync(l => l.Code == code);
    }

    public async ValueTask DisposeAsync()
    {
        await provider.DisposeAsync();

        // Havuzdaki bağlantılar kapanmadan dosya silinemez.
        SqliteConnection.ClearAllPools();
        await Task.Yield();
        File.Delete(path);
    }

    private static ApplicationUser NewUser(string id) => new()
    {
        Id = id,
        UserName = $"{id}@ornek.local",
        Email = $"{id}@ornek.local",
        FullName = $"Kurgusal {id}",
    };
}

/// <summary>Elle ileri alınabilen saat: "16 gün sonra" gibi durumlar beklemeden denenir.</summary>
public sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; private set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan duration) => Now += duration;
}

/// <summary>Oturum açmış kullanıcıyı temsil eden ClaimsPrincipal örnekleri.</summary>
public static class Users
{
    public const string Member1 = "uye1";
    public const string Member2 = "uye2";
    public const string Member3 = "uye3";
    public const string Staff = "gorevli";

    public static ClaimsPrincipal MemberPrincipal(string id) => Principal(id, AppRoles.Uye);

    public static ClaimsPrincipal StaffPrincipal() => Principal(Staff, AppRoles.Gorevli);

    // Kimlik doğrulama türü verilmemiş kimlik = oturum açmamış ziyaretçi.
    public static ClaimsPrincipal Anonymous() => new(new ClaimsIdentity());

    private static ClaimsPrincipal Principal(string id, string role) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, id), new Claim(ClaimTypes.Role, role)],
            authenticationType: "Test"));
}