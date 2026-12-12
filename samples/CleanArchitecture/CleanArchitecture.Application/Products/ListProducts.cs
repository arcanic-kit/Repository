using Arcanic.Mediator.Query.Abstractions;
using Arcanic.Mediator.Query.Abstractions.Handler;
using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Application.Products;

public sealed record ListProductsQuery : IQuery<IReadOnlyList<ProductDto>>;

public sealed class ListProductsQueryHandler(IProductRepository products) : IQueryHandler<ListProductsQuery, IReadOnlyList<ProductDto>>
{
    public async Task<IReadOnlyList<ProductDto>> HandleAsync(ListProductsQuery query, CancellationToken cancellationToken = default)
    {
        var list = await products.ListAsync(cancellationToken);

        return [.. list.Select(ProductDto.From)];
    }
}
