using Arcanic.Mediator.Command.Abstractions;
using Arcanic.Mediator.Command.Abstractions.Handler;
using Arcanic.Repository.Abstractions;
using CleanArchitecture.Domain.Products;

namespace CleanArchitecture.Application.Products;

// The new product's id, or null when the name is taken.
public sealed record CreateProductCommand(string Name, decimal Price) : ICommand<Guid?>;

// Handlers depend on the unit of work alone, and get the repositories they need from it.
public sealed class CreateProductCommandHandler(IUnitOfWork unitOfWork) : ICommandHandler<CreateProductCommand, Guid?>
{
    public async Task<Guid?> HandleAsync(CreateProductCommand command, CancellationToken cancellationToken = default)
    {
        var productRepository = unitOfWork.GetRepository<IProductRepository>();

        if (await productRepository.NameExistsAsync(command.Name.Trim(), cancellationToken))
        {
            return null;
        }

        var product = Product.Create(command.Name, command.Price);

        // The repository stages the insert; the unit of work saves it.
        await productRepository.AddAsync(product, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return product.Id;
    }
}
