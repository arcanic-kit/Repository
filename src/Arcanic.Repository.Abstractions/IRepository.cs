namespace Arcanic.Repository.Abstractions;

/// <summary>
/// Marks a repository. Implemented through <see cref="IRepository{TAggregate, TId}"/> or
/// <see cref="IReadRepository{TAggregate, TId}"/>: don't implement it directly.
/// </summary>
/// <remarks>
/// It lets <see cref="IUnitOfWork.GetRepository{TRepository}"/> accept any repository interface, such as
/// <c>IProductRepository</c> or <c>IProductReadRepository</c>, and nothing else.
/// </remarks>
public interface IRepository;
