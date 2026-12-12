using Arcanic.Repository.Abstractions;

namespace CleanArchitecture.Domain.Products;

// The write side of the product, for commands: what it loads is tracked, so the changes made to it are saved.
public interface IProductRepository : IRepository<Product, Guid>
{
    Task<Product?> GetWithReviewsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> NameExistsAsync(string name, CancellationToken cancellationToken = default);
}
