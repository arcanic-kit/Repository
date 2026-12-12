using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Application.Products;

public sealed record ProductDto(Guid Id, string Name, decimal Price, IReadOnlyList<ProductReviewDto> Reviews)
{
    public static ProductDto From(Product product) =>
        new(product.Id, product.Name, product.Price, [.. product.Reviews.Select(review => new ProductReviewDto(review.Id, review.Rating, review.Comment))]);
}

public sealed record ProductReviewDto(Guid Id, int Rating, string Comment);
