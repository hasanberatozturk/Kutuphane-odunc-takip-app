using System.ComponentModel.DataAnnotations;
using KutuphaneTakip.Models;
using Microsoft.AspNetCore.Identity;

namespace KutuphaneTakip.Data;

public class ApplicationUser : IdentityUser
{
    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [StringLength(100, ErrorMessage = "Ad soyad en fazla 100 karakter olabilir.")]
    public string FullName { get; set; } = string.Empty;

    public List<Loan> Loans { get; set; } = new();
}
