using Arcanic.Mediator.Command.Abstractions;
using Arcanic.Mediator.Command.Abstractions.Handler;
using Arcanic.Repository;
using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Application.Products;

// False when there's no such product.
public sealed record DeleteProductCommand(Guid Id) : ICommand<bool>;

public sealed class DeleteProductCommandHandler(IProductRepository products, IUnitOfWork unitOfWork)
    : ICommandHandler<DeleteProductCommand, bool>
{
    public async Task<bool> HandleAsync(DeleteProductCommand command, CancellationToken cancellationToken = default)
    {
        var product = await products.GetByIdAsync(command.Id, cancellationToken);

        if (product is null)
        {
            return false;
        }

        // The database cascades the delete to the product's reviews.
        products.Remove(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return true;
    }
}
