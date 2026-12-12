using Arcanic.Repository.Abstractions;

namespace CleanArchitecture.Domain.Products;

// The aggregate root: reviews change only through the product, and only the product has a repository.
public sealed class Product : AggregateRoot<Guid>
{
    private readonly List<ProductReview> _reviews = [];

    // For EF Core.
    private Product()
    {
    }

    private Product(Guid id, string name, decimal price) : base(id)
    {
        Name = name;
        Price = price;
    }

    public string Name { get; private set; } = string.Empty;

    public decimal Price { get; private set; }

    public IReadOnlyCollection<ProductReview> Reviews => _reviews;

    public static Product Create(string name, decimal price)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(price);

        return new Product(Guid.NewGuid(), name.Trim(), price);
    }

    // Rebuilds a stored product, without the rules of Create: for a repository that maps rows itself, such as the Dapper read side.
    public static Product Restore(Guid id, string name, decimal price, IEnumerable<ProductReview> reviews)
    {
        var product = new Product(id, name, price);
        product._reviews.AddRange(reviews);
        return product;
    }

    public void ChangePrice(decimal price)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(price);

        Price = price;
    }

    // The review's Guid key is generated here, in the domain: EfCoreRepository.Update stages it as new.
    public ProductReview AddReview(int rating, string comment)
    {
        var review = ProductReview.Create(rating, comment);
        _reviews.Add(review);
        return review;
    }
}
