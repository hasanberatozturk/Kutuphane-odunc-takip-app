using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using KutuphaneTakip.Data;
using KutuphaneTakip.Models;

namespace KutuphaneTakip.Services;

/// <summary>
/// Bir kitabın ekranda gösterilen bilgileri.
/// AvailableCopies veritabanında saklanmaz; her sorguda toplam kopyadan iade edilmemiş kayıtlar çıkarılarak hesaplanır.
/// </summary>
public sealed record BookInfo(
    int Id,
    string Title,
    string Author,
    int CategoryId,
    string CategoryName,
    string? Publisher,
    int PublishYear,
    string? CoverImageUrl,
    int TotalCopies,
    int AvailableCopies);

public class CatalogService(IDbContextFactory<ApplicationDbContext> dbFactory)
{
    // Türkçe sıralama: "Çocuk" "Dünya"dan önce, "Şeker" "Suç"tan sonra gelir.
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly StringComparer TurkishComparer = StringComparer.Create(Turkish, ignoreCase: true);

    public async Task<List<Category>> GetCategoriesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var categories = await db.Categories.AsNoTracking().ToListAsync();
        return categories.OrderBy(c => c.Name, TurkishComparer).ToList();
    }

    public async Task<List<BookInfo>> SearchBooksAsync(string? search, int? categoryId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        var query = db.Books.AsNoTracking();
        if (categoryId is not null)
        {
            query = query.Where(b => b.CategoryId == categoryId);
        }

        var books = await ProjectToInfo(query).ToListAsync();

        // Ad/yazar araması bellekte yapılır. SQLite büyük/küçük harf ayrımını yalnızca İngilizce harflerde
        // yok sayar; veritabanında arasaydık "ince" yazınca "İnce Memed" bulunmazdı.
        // Katalog birkaç düzine kitap olduğu için bu yöntem yeterli.
        var term = Fold(search?.Trim() ?? "");
        if (term.Length > 0)
        {
            books = books
                .Where(b => Fold(b.Title).Contains(term) || Fold(b.Author).Contains(term))
                .ToList();
        }

        return books.OrderBy(b => b.Title, TurkishComparer).ToList();
    }

    public async Task<BookInfo?> GetBookAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await ProjectToInfo(db.Books.AsNoTracking().Where(b => b.Id == id)).FirstOrDefaultAsync();
    }

    // Tek bir SQL sorgusunda kitabı, kategori adını ve iade edilmemiş kayıt sayısını getirir.
    private static IQueryable<BookInfo> ProjectToInfo(IQueryable<Book> books) =>
        books.Select(b => new BookInfo(
            b.Id,
            b.Title,
            b.Author,
            b.CategoryId,
            b.Category!.Name,
            b.Publisher,
            b.PublishYear,
            b.CoverImageUrl,
            b.TotalCopies,
            b.TotalCopies - b.Loans.Count(l => l.ReturnedAt == null)));

    // Aramada büyük/küçük harf ve Türkçe karakter ayrımı yapılmaz:
    // "INCE", "ince" ve "İnce" aynıdır; "kurk" "Kürk"ü, "calikusu" "Çalıkuşu"nu bulur.
    private static string Fold(string text)
    {
        // Türkçe küçük harfe çevir (I -> ı, İ -> i), sonra harfleri işaretlerinden ayır (ü -> u + ¨).
        var decomposed = text.ToLower(Turkish).Normalize(NormalizationForm.FormD);

        var result = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            // Ayrılan işaretleri (¨, ¸, ˘, ´) at; noktasız ı'yı i yap.
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }
            result.Append(ch == 'ı' ? 'i' : ch);
        }
        return result.ToString();
    }
}