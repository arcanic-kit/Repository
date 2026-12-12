using Arcanic.Repository.Abstractions.Tests.Data;

namespace Arcanic.Repository.Abstractions.Tests;

public class EntityTests
{
    [Fact]
    public void Equals_SameInstance_ReturnsTrue()
    {
        // Arrange
        var entity = new Customer(Guid.NewGuid());

        // Act
        var equal = entity.Equals(entity);

        // Assert
        Assert.True(equal);
    }

    [Fact]
    public void Equals_SameTypeAndId_ReturnsTrue()
    {
        // Arrange
        var id = Guid.NewGuid();
        var first = new Customer(id);
        var second = new Customer(id);

        // Act & Assert
        Assert.True(first.Equals(second));
        Assert.True(first.Equals((object)second));
        Assert.True(first == second);
        Assert.False(first != second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void Equals_DifferentId_ReturnsFalse()
    {
        // Arrange
        var first = new Customer(Guid.NewGuid());
        var second = new Customer(Guid.NewGuid());

        // Act & Assert
        Assert.False(first.Equals(second));
        Assert.False(first == second);
        Assert.True(first != second);
    }

    [Fact]
    public void Equals_DifferentTypeSameId_ReturnsFalse()
    {
        // Arrange
        var id = Guid.NewGuid();
        var customer = new Customer(id);
        var supplier = new Supplier(id);

        // Act & Assert
        Assert.False(customer.Equals(supplier));
        Assert.False(customer == supplier);
        Assert.NotEqual(customer.GetHashCode(), supplier.GetHashCode());
    }

    [Fact]
    public void Equals_Null_ReturnsFalse()
    {
        // Arrange
        var entity = new Customer(Guid.NewGuid());

        // Act & Assert
        Assert.False(entity.Equals(null));
        Assert.False(entity.Equals((object?)null));
        Assert.False(entity == null);
        Assert.True(entity != null);
    }

    [Fact]
    public void EqualityOperator_BothNull_ReturnsTrue()
    {
        // Arrange
        Customer? first = null;
        Customer? second = null;

        // Act & Assert
        Assert.True(first == second);
        Assert.False(first != second);
    }

    [Fact]
    public void Equals_ObjectOfOtherType_ReturnsFalse()
    {
        // Arrange
        var id = Guid.NewGuid();
        var entity = new Customer(id);

        // Act
        var equal = entity.Equals((object)id);

        // Assert
        Assert.False(equal);
    }

    [Fact]
    public void Id_CreatedWithId_IsThatId()
    {
        // Arrange & Act
        var order = new Order(42);

        // Assert
        Assert.Equal(42, order.Id);
    }

    [Fact]
    public void Id_CreatedWithoutId_IsDefault()
    {
        // Arrange & Act
        var order = new Order();

        // Assert
        Assert.Equal(0, order.Id);
    }
}
