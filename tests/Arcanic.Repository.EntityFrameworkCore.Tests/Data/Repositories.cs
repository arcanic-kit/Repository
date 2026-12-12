using Arcanic.Repository.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Arcanic.Repository.EntityFrameworkCore.Tests.Data;

public interface IProductRepository : IRepository<Product, Guid>
{
    Task<Product?> GetWithVariantsAsync(Guid id, CancellationToken cancellationToken = default);
}

// Internal, as repositories usually are: assembly scanning includes it by default.
internal sealed class ProductRepository(ShopDbContext dbContext)
    : EfCoreRepository<ShopDbContext, Product, Guid>(dbContext), IProductRepository
{
    public Task<Product?> GetWithVariantsAsync(Guid id, CancellationToken cancellationToken = default) =>
        Set.Include(product => product.Variants).ThenInclude(variant => variant.Barcodes)
            .FirstOrDefaultAsync(product => product.Id == id, cancellationToken);
}

// Public, with no interface of its own: registered as IRepository<Category, int> only.
public sealed class CategoryRepository(ShopDbContext dbContext)
    : EfCoreRepository<ShopDbContext, Category, int>(dbContext);

public interface IProductReadRepository : IReadRepository<Product, Guid>
{
    Task<Product?> GetWithVariantsAsync(Guid id, CancellationToken cancellationToken = default);
}

// The read side of the product, internal like its write side.
internal sealed class ProductReadRepository(ShopDbContext dbContext)
    : EfCoreReadRepository<ShopDbContext, Product, Guid>(dbContext), IProductReadRepository
{
    public Task<Product?> GetWithVariantsAsync(Guid id, CancellationToken cancellationToken = default) =>
        Query.Include(product => product.Variants).FirstOrDefaultAsync(product => product.Id == id, cancellationToken);
}

// Public, with no interface of its own: registered as IReadRepository<Category, int> only.
public sealed class CategoryReadRepository(ShopDbContext dbContext)
    : EfCoreReadRepository<ShopDbContext, Category, int>(dbContext);

// Not registrable: abstract, or not a repository.
public abstract class AbstractCategoryRepository(ShopDbContext dbContext)
    : EfCoreRepository<ShopDbContext, Category, int>(dbContext);

public sealed class NotARepository;
