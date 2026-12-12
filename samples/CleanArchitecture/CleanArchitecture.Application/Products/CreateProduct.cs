using Arcanic.Mediator.Command.Abstractions;
using Arcanic.Mediator.Command.Abstractions.Handler;
using Arcanic.Repository;
using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Application.Products;

// The new product's id, or null when the name is taken.
public sealed record CreateProductCommand(string Name, decimal Price) : ICommand<Guid?>;

public sealed class CreateProductCommandHandler(IProductRepository products, IUnitOfWork unitOfWork)
    : ICommandHandler<CreateProductCommand, Guid?>
{
    public async Task<Guid?> HandleAsync(CreateProductCommand command, CancellationToken cancellationToken = default)
    {
        if (await products.NameExistsAsync(command.Name.Trim(), cancellationToken))
        {
            return null;
        }

        var product = Product.Create(command.Name, command.Price);

        // The repository stages the insert; the unit of work saves it.
        await products.AddAsync(product, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return product.Id;
    }
}
