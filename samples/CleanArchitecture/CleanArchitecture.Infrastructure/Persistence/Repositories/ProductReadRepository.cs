using Arcanic.Repository;
using CleanArchitecture.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace CleanArchitecture.Infrastructure.Persistence.Repositories;

// GetByIdAsync, ExistsAsync and CountAsync come from EfCoreReadRepository. Every query starts from Query, which tracks nothing.
internal sealed class ProductReadRepository(AppDbContext dbContext)
    : EfCoreReadRepository<AppDbContext, Product, Guid>(dbContext), IProductReadRepository
{
    public Task<Product?> GetWithReviewsAsync(Guid id, CancellationToken cancellationToken = default) =>
        Query.Include(product => product.Reviews).FirstOrDefaultAsync(product => product.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken = default) =>
        await Query.Include(product => product.Reviews).OrderBy(product => product.Name).ToListAsync(cancellationToken);
}
