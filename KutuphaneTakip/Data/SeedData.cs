using KutuphaneTakip.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KutuphaneTakip.Data;

public static class SeedData
{
    // Demo şifresi: Identity kuralları gereği en az 6 karakter, büyük harf, küçük harf, rakam ve sembol.
    // Kendi şifreni yaz ve README'deki deneme hesapları bölümüne ekle.
    private const string DemoPassword = "Fuasguare.2003";

    private const string OverdueLoanCode = "SEED0001";

    public static async Task InitializeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        // Veritabanı yoksa oluşturur, varsa yalnızca eksik migration'ları uygular.
        await db.Database.MigrateAsync();

        // 1) Roller
        foreach (var role in new[] { AppRoles.Uye, AppRoles.Gorevli })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                EnsureSucceeded(await roleManager.CreateAsync(new IdentityRole(role)), $"'{role}' rolü");
            }
        }

        // 2) Hesaplar (kurgusal)
        var uye1 = await EnsureUserAsync(userManager, "uye1@ornek.local", "Deniz Örnekoğlu", AppRoles.Uye);
        await EnsureUserAsync(userManager, "uye2@ornek.local", "Ece Denemeci", AppRoles.Uye);
        await EnsureUserAsync(userManager, "gorevli@ornek.local", "Kemal Kayıtçı", AppRoles.Gorevli);

        // 3) Kategoriler ve kitaplar: yalnızca hiç kategori yoksa eklenir.
        if (!await db.Categories.AnyAsync())
        {
            var turk = new Category { Name = "Türk Edebiyatı" };
            var dunya = new Category { Name = "Dünya Klasikleri" };
            var bilimKurgu = new Category { Name = "Bilim Kurgu ve Distopya" };
            var cocuk = new Category { Name = "Çocuk ve Gençlik" };
            var bilim = new Category { Name = "Bilim ve Tarih" };
            db.Categories.AddRange(turk, dunya, bilimKurgu, cocuk, bilim);

            // PublishYear: eserin ilk yayın yılı. Publisher: bilinen Türkçe baskısının yayınevi.
            db.Books.AddRange(
                Book("Tutunamayanlar", "Oğuz Atay", turk, "İletişim Yayınları", 1972, 2),
                Book("Saatleri Ayarlama Enstitüsü", "Ahmet Hamdi Tanpınar", turk, "Dergâh Yayınları", 1961, 2),
                Book("İnce Memed", "Yaşar Kemal", turk, "Yapı Kredi Yayınları", 1955, 3),
                Book("Kürk Mantolu Madonna", "Sabahattin Ali", turk, "Yapı Kredi Yayınları", 1943, 1), // son kopya senaryosu
                Book("Çalıkuşu", "Reşat Nuri Güntekin", turk, "İnkılâp Kitabevi", 1922, 2),
                Book("Suç ve Ceza", "Fyodor Dostoyevski", dunya, "İş Bankası Kültür Yayınları", 1866, 2),
                Book("Sefiller", "Victor Hugo", dunya, "İş Bankası Kültür Yayınları", 1862, 2),
                Book("Don Kişot", "Miguel de Cervantes", dunya, "İş Bankası Kültür Yayınları", 1605, 1),
                Book("Savaş ve Barış", "Lev Tolstoy", dunya, "İş Bankası Kültür Yayınları", 1869, 2),
                Book("Madam Bovary", "Gustave Flaubert", dunya, "İş Bankası Kültür Yayınları", 1857, 1),
                Book("1984", "George Orwell", bilimKurgu, "Can Yayınları", 1949, 4),
                Book("Hayvan Çiftliği", "George Orwell", bilimKurgu, "Can Yayınları", 1945, 3),
                Book("Fahrenheit 451", "Ray Bradbury", bilimKurgu, "İthaki Yayınları", 1953, 2),
                Book("Cesur Yeni Dünya", "Aldous Huxley", bilimKurgu, "İthaki Yayınları", 1932, 2),
                Book("Küçük Prens", "Antoine de Saint-Exupéry", cocuk, "Can Çocuk Yayınları", 1943, 3),
                Book("Şeker Portakalı", "José Mauro de Vasconcelos", cocuk, "Can Yayınları", 1968, 2),
                Book("Kozmos", "Carl Sagan", bilim, "Altın Kitaplar", 1980, 1),
                Book("Sapiens", "Yuval Noah Harari", bilim, "Kolektif Kitap", 2011, 2));

            await db.SaveChangesAsync();
        }

        // 4) uye1 adına gecikmiş kayıt: koduna göre kontrol edilir; demoda iade edilse bile yeniden oluşturulmaz.
        if (!await db.Loans.AnyAsync(l => l.Code == OverdueLoanCode))
        {
            var book = await db.Books.FirstOrDefaultAsync(b => b.Title == "Suç ve Ceza");
            if (book is not null)
            {
                var borrowedAt = DateTime.UtcNow.AddDays(-20);
                db.Loans.Add(new Loan
                {
                    Code = OverdueLoanCode,
                    BookId = book.Id,
                    MemberId = uye1.Id,
                    BorrowedAt = borrowedAt,
                    DueAt = borrowedAt.AddDays(14), // seed anında 6 gün gecikmiş
                });
                await db.SaveChangesAsync();
            }
        }
    }

    private static Book Book(string title, string author, Category category, string publisher, int year, int copies) =>
        new()
        {
            Title = title,
            Author = author,
            Category = category,
            Publisher = publisher,
            PublishYear = year,
            TotalCopies = copies,
        };

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> userManager, string email, string fullName, string role)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true, // şablonda e-posta onayı zorunlu; onaysız hesap giriş yapamaz
                FullName = fullName,
            };
            EnsureSucceeded(await userManager.CreateAsync(user, DemoPassword), email);
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            EnsureSucceeded(await userManager.AddToRoleAsync(user, role), $"{email} rol ataması");
        }

        return user;
    }

    // Identity hata döndürürse (ör. şifre kurala uymuyorsa) uygulama açılışta anlaşılır bir mesajla durur.
    private static void EnsureSucceeded(IdentityResult result, string what)
    {
        if (!result.Succeeded)
        {
            var errors = string.Join(" ", result.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Seed başarısız ({what}): {errors}");
        }
    }
}