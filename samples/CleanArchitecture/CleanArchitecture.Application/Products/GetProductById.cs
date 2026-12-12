using Arcanic.Mediator.Query.Abstractions;
using Arcanic.Mediator.Query.Abstractions.Handler;
using Arcanic.Repository;
using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Application.Products;

public sealed record GetProductByIdQuery(Guid Id) : IQuery<ProductDto?>;

public sealed class GetProductByIdQueryHandler(IUnitOfWork unitOfWork) : IQueryHandler<GetProductByIdQuery, ProductDto?>
{
    public async Task<ProductDto?> HandleAsync(GetProductByIdQuery query, CancellationToken cancellationToken = default)
    {
        var product = await unitOfWork.GetRepository<IProductRepository>().GetWithReviewsAsync(query.Id, cancellationToken);

        return product is null ? null : ProductDto.From(product);
    }
}
