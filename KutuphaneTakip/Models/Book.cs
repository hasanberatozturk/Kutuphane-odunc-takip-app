using System.ComponentModel.DataAnnotations;

namespace KutuphaneTakip.Models;

public class Book
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Kitap başlığı zorunludur.")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Yazar bilgisi zorunludur.")]
    public string Author { get; set; } = string.Empty;

    public int CategoryId { get; set; }

    public Category? Category { get; set; }

    public string? Publisher { get; set; }

    [Range(1450, 2100, ErrorMessage = "Geçerli bir basım yılı giriniz.")]
    public int PublishYear { get; set; }

    public string? CoverImageUrl { get; set; }

    [Range(0, int.MaxValue, ErrorMessage = "Toplam kopya sayısı 0 veya daha büyük olmalıdır.")]
    public int TotalCopies { get; set; }

    public List<Loan> Loans { get; set; } = new();
}