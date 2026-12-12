using Arcanic.Repository;
using CleanArchitecture.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace CleanArchitecture.Infrastructure.Persistence.Repositories;

// GetByIdAsync, AddAsync, Update and Remove come from EfCoreRepository; only the product's own queries are written here.
internal sealed class ProductRepository(AppDbContext dbContext)
    : EfCoreRepository<AppDbContext, Product, Guid>(dbContext), IProductRepository
{
    public Task<Product?> GetWithReviewsAsync(Guid id, CancellationToken cancellationToken = default) =>
        Set.Include(product => product.Reviews).FirstOrDefaultAsync(product => product.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken = default) =>
        await Set.AsNoTracking().Include(product => product.Reviews).OrderBy(product => product.Name).ToListAsync(cancellationToken);

    public Task<bool> NameExistsAsync(string name, CancellationToken cancellationToken = default) =>
        Set.AnyAsync(product => product.Name == name, cancellationToken);
}
