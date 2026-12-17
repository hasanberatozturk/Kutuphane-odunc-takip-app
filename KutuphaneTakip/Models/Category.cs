using System.ComponentModel.DataAnnotations;

namespace KutuphaneTakip.Models;

public class Category
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Kategori adı zorunludur.")]
    [StringLength(50, ErrorMessage = "Kategori adı en fazla 50 karakter olabilir.")]
    public string Name { get; set; } = string.Empty;

    public List<Book> Books { get; set; } = new();
}