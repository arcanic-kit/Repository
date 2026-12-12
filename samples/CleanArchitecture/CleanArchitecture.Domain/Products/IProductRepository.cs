using Arcanic.Repository;

namespace CleanArchitecture.Domain.Products;

// The product's repository: the operations every aggregate shares, plus the queries this one needs.
public interface IProductRepository : IRepository<Product, Guid>
{
    Task<Product?> GetWithReviewsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken = default);

    Task<bool> NameExistsAsync(string name, CancellationToken cancellationToken = default);
}
