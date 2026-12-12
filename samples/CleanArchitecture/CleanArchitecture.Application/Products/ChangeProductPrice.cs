using Arcanic.Mediator.Command.Abstractions;
using Arcanic.Mediator.Command.Abstractions.Handler;
using Arcanic.Repository.Abstractions;
using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Application.Products;

// False when there's no such product.
public sealed record ChangeProductPriceCommand(Guid Id, decimal Price) : ICommand<bool>;

public sealed class ChangeProductPriceCommandHandler(IUnitOfWork unitOfWork) : ICommandHandler<ChangeProductPriceCommand, bool>
{
    public async Task<bool> HandleAsync(ChangeProductPriceCommand command, CancellationToken cancellationToken = default)
    {
        var productRepository = unitOfWork.GetRepository<IProductRepository>();

        // Tracked: the change made to it is saved by the unit of work.
        var product = await productRepository.GetByIdAsync(command.Id, cancellationToken);

        if (product is null)
        {
            return false;
        }

        product.ChangePrice(command.Price);
        productRepository.Update(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return true;
    }
}
