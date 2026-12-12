using Arcanic.Repository.Abstractions;

namespace CleanArchitecture.Domain.Products;

// An entity of the product aggregate: it has an identity, but no repository of its own.
public sealed class ProductReview : Entity<Guid>
{
    // For EF Core.
    private ProductReview()
    {
    }

    private ProductReview(Guid id, int rating, string comment) : base(id)
    {
        Rating = rating;
        Comment = comment;
    }

    public int Rating { get; private set; }

    public string Comment { get; private set; } = string.Empty;

    internal static ProductReview Create(int rating, string comment)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rating, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rating, 5);

        return new ProductReview(Guid.NewGuid(), rating, comment.Trim());
    }

    // Rebuilds a stored review, without the rules of Create: see Product.Restore.
    public static ProductReview Restore(Guid id, int rating, string comment) => new(id, rating, comment);
}
