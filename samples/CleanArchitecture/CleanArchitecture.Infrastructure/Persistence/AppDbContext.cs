using CleanArchitecture.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace CleanArchitecture.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>(product =>
        {
            product.HasKey(p => p.Id);
            product.Property(p => p.Name).IsRequired().HasMaxLength(200);
            product.HasIndex(p => p.Name).IsUnique();
            // SQLite has no decimal type: stored as TEXT, which keeps the exact value.
            product.Property(p => p.Price).HasConversion<string>();

            // The reviews belong to the product: a required relationship, so a review removed from the collection is
            // deleted, and deleting the product deletes its reviews.
            product.HasMany(p => p.Reviews).WithOne().HasForeignKey("ProductId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            product.Navigation(p => p.Reviews).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<ProductReview>(review =>
        {
            review.HasKey(r => r.Id);
            review.Property(r => r.Comment).IsRequired().HasMaxLength(2000);
        });
    }
}
