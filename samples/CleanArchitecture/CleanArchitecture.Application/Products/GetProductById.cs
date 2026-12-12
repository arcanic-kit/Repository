using Arcanic.Mediator.Query.Abstractions;
using Arcanic.Mediator.Query.Abstractions.Handler;
using Arcanic.Repository.Abstractions;
using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Application.Products;

public sealed record GetProductByIdQuery(Guid Id) : IQuery<ProductDto?>;

// Queries read through the read repository: nothing they load is tracked.
public sealed class GetProductByIdQueryHandler(IUnitOfWork unitOfWork) : IQueryHandler<GetProductByIdQuery, ProductDto?>
{
    public async Task<ProductDto?> HandleAsync(GetProductByIdQuery query, CancellationToken cancellationToken = default)
    {
        var productReadRepository = unitOfWork.GetRepository<IProductReadRepository>();
        var product = await productReadRepository.GetWithReviewsAsync(query.Id, cancellationToken);

        return product is null ? null : ProductDto.From(product);
    }
}
