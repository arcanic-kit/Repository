using Arcanic.Mediator.Query.Abstractions;
using Arcanic.Mediator.Query.Abstractions.Handler;
using Arcanic.Repository.Abstractions;
using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Application.Products;

public sealed record ListProductsQuery : IQuery<IReadOnlyList<ProductDto>>;

public sealed class ListProductsQueryHandler(IUnitOfWork unitOfWork) : IQueryHandler<ListProductsQuery, IReadOnlyList<ProductDto>>
{
    public async Task<IReadOnlyList<ProductDto>> HandleAsync(ListProductsQuery query, CancellationToken cancellationToken = default)
    {
        var productReadRepository = unitOfWork.GetRepository<IProductReadRepository>();
        var products = await productReadRepository.ListAsync(cancellationToken);

        return [.. products.Select(ProductDto.From)];
    }
}
