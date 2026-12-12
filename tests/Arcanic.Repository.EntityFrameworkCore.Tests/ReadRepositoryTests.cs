using Arcanic.Repository.EntityFrameworkCore.Tests.Data;
using Microsoft.EntityFrameworkCore;

namespace Arcanic.Repository.EntityFrameworkCore.Tests;

public sealed class ReadRepositoryTests : IDisposable
{
    private readonly SqliteDatabase _database = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task GetByIdAsync_Existing_ReturnsUntrackedRoot()
    {
        // Arrange
        var product = await SeedProductAsync("Mouse");
        await using var context = _database.CreateContext();
        var readRepository = new ProductReadRepository(context);

        // Act
        var loaded = await readRepository.GetByIdAsync(product.Id, CancellationToken);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("Mouse", loaded.Name);
        Assert.Equal(EntityState.Detached, context.Entry(loaded).State);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetByIdAsync_DatabaseGeneratedIntId_ReturnsRoot()
    {
        // Arrange
        var category = await SeedCategoryAsync("Peripherals");
        await using var context = _database.CreateContext();
        var readRepository = new CategoryReadRepository(context);

        // Act
        var loaded = await readRepository.GetByIdAsync(category.Id, CancellationToken);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("Peripherals", loaded.Name);
    }

    [Fact]
    public async Task GetByIdAsync_Missing_ReturnsNull()
    {
        // Arrange
        await using var context = _database.CreateContext();
        var readRepository = new CategoryReadRepository(context);

        // Act
        var loaded = await readRepository.GetByIdAsync(404, CancellationToken);

        // Assert
        Assert.Null(loaded);
    }

    [Fact]
    public async Task CustomQuery_FromQuery_ReturnsUntrackedGraph()
    {
        // Arrange
        var product = await SeedProductAsync("Keyboard", "KB-US", "KB-FR");
        await using var context = _database.CreateContext();
        var readRepository = new ProductReadRepository(context);

        // Act
        var loaded = await readRepository.GetWithVariantsAsync(product.Id, CancellationToken);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal(2, loaded.Variants.Count);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ExistsAsync_Existing_ReturnsTrue()
    {
        // Arrange
        var product = await SeedProductAsync("Webcam");
        await using var context = _database.CreateContext();
        var readRepository = new ProductReadRepository(context);

        // Act
        var exists = await readRepository.ExistsAsync(product.Id, CancellationToken);

        // Assert
        Assert.True(exists);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ExistsAsync_Missing_ReturnsFalse()
    {
        // Arrange
        await SeedProductAsync("Webcam");
        await using var context = _database.CreateContext();
        var readRepository = new ProductReadRepository(context);

        // Act
        var exists = await readRepository.ExistsAsync(Guid.NewGuid(), CancellationToken);

        // Assert
        Assert.False(exists);
    }

    [Fact]
    public async Task CountAsync_SomeRoots_CountsRootsOnly()
    {
        // Arrange
        await SeedProductAsync("Speaker", "SPK-1", "SPK-2");
        await SeedProductAsync("Headset");
        await SeedCategoryAsync("Audio");
        await using var context = _database.CreateContext();
        var readRepository = new ProductReadRepository(context);

        // Act
        var count = await readRepository.CountAsync(CancellationToken);

        // Assert
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task CountAsync_NoRoots_ReturnsZero()
    {
        // Arrange
        await using var context = _database.CreateContext();
        var readRepository = new CategoryReadRepository(context);

        // Act
        var count = await readRepository.CountAsync(CancellationToken);

        // Assert
        Assert.Equal(0, count);
    }

    [Fact]
    public void Constructor_NullContext_Throws()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new CategoryReadRepository(null!));
    }

    private async Task<Product> SeedProductAsync(string name, params string[] skus)
    {
        var product = Product.Create(name);

        foreach (var sku in skus)
        {
            product.AddVariant(sku);
        }

        await using var context = _database.CreateContext();
        context.Add(product);
        await context.SaveChangesAsync(CancellationToken);
        return product;
    }

    private async Task<Category> SeedCategoryAsync(string name)
    {
        var category = new Category(name);

        await using var context = _database.CreateContext();
        context.Add(category);
        await context.SaveChangesAsync(CancellationToken);
        return category;
    }
}
