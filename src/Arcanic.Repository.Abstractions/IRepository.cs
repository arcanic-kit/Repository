namespace Arcanic.Repository;

/// <summary>
/// Marks a repository. Implemented through <see cref="IRepository{TAggregate, TId}"/>: don't implement it directly.
/// </summary>
/// <remarks>
/// It lets <see cref="IUnitOfWork.GetRepository{TRepository}"/> accept any repository interface, such as
/// <c>IProductRepository</c>, and nothing else.
/// </remarks>
public interface IRepository;
