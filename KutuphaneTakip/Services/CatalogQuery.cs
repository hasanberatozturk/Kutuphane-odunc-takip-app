using System.ComponentModel.DataAnnotations;
using System.Security.Permissions;

namespace KutuphaneTakip.Services;

/// <summary>Katalog arama formunun modeli.</summary>
public class CatalogQuery
{
    [StringLength(100, ErrorMessage = "Arama metni en fazla 100 karakter olabilir.")]
    public string? Search { get; set; }
    public int? CategoryId { get; set; }
}