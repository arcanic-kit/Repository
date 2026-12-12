namespace Arcanic.Repository.Abstractions.Tests.Data;

public sealed class Customer(Guid id) : Entity<Guid>(id);

public sealed class Supplier(Guid id) : Entity<Guid>(id);

public sealed class Order : AggregateRoot<int>
{
    public Order()
    {
    }

    public Order(int id) : base(id)
    {
    }
}
