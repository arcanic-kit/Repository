using System.Globalization;
using Arcanic.Repository;
using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Infrastructure.Persistence.Repositories;

// The read side on Dapper, the write side (ProductRepository) on EF Core. Through IDbSession, the queries run on the
// SQLite connection UseDapperSqlite gives Dapper, not the AppDbContext's. ExistsAsync and CountAsync come from
// DapperReadRepository.
internal sealed class ProductReadRepository(IDbSession session)
    : DapperReadRepository<Product, Guid>(session), IProductReadRepository
{
    private const string SelectProducts = "SELECT Id, Name, Price FROM Product";
    private const string SelectReviews = "SELECT Id, ProductId, Rating, Comment FROM ProductReview";

    public override async Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var product = await QuerySingleOrDefaultAsync<ProductRow>($"{SelectProducts} WHERE Id = @id", new { id }, cancellationToken);
        return product?.ToProduct([]);
    }

    public async Task<Product?> GetWithReviewsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var product = await QuerySingleOrDefaultAsync<ProductRow>($"{SelectProducts} WHERE Id = @id", new { id }, cancellationToken);
        if (product is null)
        {
            return null;
        }

        var reviews = await QueryAsync<ReviewRow>($"{SelectReviews} WHERE ProductId = @id", new { id }, cancellationToken);
        return product.ToProduct(reviews);
    }

    public async Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken = default)
    {
        var products = await QueryAsync<ProductRow>($"{SelectProducts} ORDER BY Name", cancellationToken: cancellationToken);
        var reviews = (await QueryAsync<ReviewRow>(SelectReviews, cancellationToken: cancellationToken)).ToLookup(review => review.ProductId);

        return products.Select(product => product.ToProduct(reviews[product.Id])).ToList();
    }

    // The rows as stored: Price is TEXT, written by EF Core with the invariant culture.
    private sealed class ProductRow
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public string Price { get; init; } = string.Empty;

        public Product ToProduct(IEnumerable<ReviewRow> reviews) =>
            Product.Restore(
                Id,
                Name,
                decimal.Parse(Price, CultureInfo.InvariantCulture),
                reviews.Select(static review => ProductReview.Restore(review.Id, review.Rating, review.Comment)));
    }

    private sealed class ReviewRow
    {
        public Guid Id { get; init; }

        public Guid ProductId { get; init; }

        public int Rating { get; init; }

        public string Comment { get; init; } = string.Empty;
    }
}
