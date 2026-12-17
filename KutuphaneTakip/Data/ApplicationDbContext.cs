using KutuphaneTakip.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace KutuphaneTakip.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Book> Books => Set<Book>();
    public DbSet<Loan> Loans => Set<Loan>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Identity tablolarını (AspNetUsers, AspNetRoles...) kurar. İlk satırda olmalı.
        base.OnModelCreating(builder);

        builder.Entity<Category>(entity =>
        {
            entity.HasIndex(c => c.Name).IsUnique();
        });

        builder.Entity<Book>(entity =>
        {
            entity.HasOne(b => b.Category)
                  .WithMany(c => c.Books)
                  .HasForeignKey(b => b.CategoryId)
                  .OnDelete(DeleteBehavior.Restrict);

            // Toplam kopya veritabanı düzeyinde de negatif olamaz.
            entity.ToTable(t => t.HasCheckConstraint("CK_Books_TotalCopies", "\"TotalCopies\" >= 0"));
        });

        builder.Entity<Loan>(entity =>
        {
            entity.HasIndex(l => l.Code).IsUnique();

            // Aynı üye, aynı kitabın iade edilmemiş ikinci kaydını açamaz (veritabanı güvencesi).
            entity.HasIndex(l => new { l.BookId, l.MemberId })
                  .IsUnique()
                  .HasFilter("\"ReturnedAt\" IS NULL");

            // Restrict: ödünç geçmişi olan kitap veya üye silinemez.
            entity.HasOne(l => l.Book)
                  .WithMany(b => b.Loans)
                  .HasForeignKey(l => l.BookId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(l => l.Member)
                  .WithMany(u => u.Loans)
                  .HasForeignKey(l => l.MemberId)
                  .OnDelete(DeleteBehavior.Restrict);
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Bütün DateTime ve DateTime? alanlarına UTC dönüştürücüsü uygulanır.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }
}