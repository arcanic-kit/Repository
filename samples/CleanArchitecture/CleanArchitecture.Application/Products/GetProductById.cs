using Arcanic.Mediator.Query.Abstractions;
using Arcanic.Mediator.Query.Abstractions.Handler;
using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Application.Products;

public sealed record GetProductByIdQuery(Guid Id) : IQuery<ProductDto?>;

public sealed class GetProductByIdQueryHandler(IProductRepository products) : IQueryHandler<GetProductByIdQuery, ProductDto?>
{
    public async Task<ProductDto?> HandleAsync(GetProductByIdQuery query, CancellationToken cancellationToken = default)
    {
        var product = await products.GetWithReviewsAsync(query.Id, cancellationToken);

        return product is null ? null : ProductDto.From(product);
    }
}
