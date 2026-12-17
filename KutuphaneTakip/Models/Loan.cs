using KutuphaneTakip.Data;
using System.ComponentModel.DataAnnotations;
namespace KutuphaneTakip.Models;

public class Loan
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Ödünç kodu zorunludur.")]
    [StringLength(20, ErrorMessage = "Kod en fazla 20 karakter olabilir.")]
    public string Code { get; set; } = string.Empty;

    public int BookId { get; set; }

    public Book? Book { get; set; }

    [Required(ErrorMessage = "Üye kimliği zorunludur.")]
    public string MemberId { get; set; } = string.Empty;

    public ApplicationUser? Member { get; set; }

    public DateTime BorrowedAt { get; set; }

    public DateTime DueAt { get; set; }

    public bool IsExtended { get; set; }

    public DateTime? ExtendedAt { get; set; }

    public DateTime? ReturnedAt { get; set; }
}