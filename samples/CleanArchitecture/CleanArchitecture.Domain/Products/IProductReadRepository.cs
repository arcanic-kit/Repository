using Arcanic.Repository.Abstractions;

namespace CleanArchitecture.Domain.Products;

// The read side of the product, for queries: what it returns is untracked.
public interface IProductReadRepository : IReadRepository<Product, Guid>
{
    Task<Product?> GetWithReviewsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken = default);
}
