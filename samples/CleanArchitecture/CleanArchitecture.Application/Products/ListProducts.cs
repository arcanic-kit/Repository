using Arcanic.Mediator.Query.Abstractions;
using Arcanic.Mediator.Query.Abstractions.Handler;
using Arcanic.Repository;
using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Application.Products;

public sealed record ListProductsQuery : IQuery<IReadOnlyList<ProductDto>>;

public sealed class ListProductsQueryHandler(IUnitOfWork unitOfWork) : IQueryHandler<ListProductsQuery, IReadOnlyList<ProductDto>>
{
    public async Task<IReadOnlyList<ProductDto>> HandleAsync(ListProductsQuery query, CancellationToken cancellationToken = default)
    {
        var list = await unitOfWork.GetRepository<IProductRepository>().ListAsync(cancellationToken);

        return [.. list.Select(ProductDto.From)];
    }
}
