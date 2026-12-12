using Arcanic.Repository.EntityFrameworkCore.Tests.Data;
using Microsoft.EntityFrameworkCore;

namespace Arcanic.Repository.EntityFrameworkCore.Tests;

public sealed class RepositoryTests : IDisposable
{
    private readonly SqliteDatabase _database = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task GetByIdAsync_Existing_ReturnsTrackedRoot()
    {
        // Arrange
        var product = await SeedProductAsync("Keyboard");
        await using var context = _database.CreateContext();
        var repository = new ProductRepository(context);

        // Act
        var loaded = await repository.GetByIdAsync(product.Id, CancellationToken);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("Keyboard", loaded.Name);
        Assert.Equal(EntityState.Unchanged, context.Entry(loaded).State);
    }

    [Fact]
    public async Task GetByIdAsync_Missing_ReturnsNull()
    {
        // Arrange
        await using var context = _database.CreateContext();
        var repository = new ProductRepository(context);

        // Act
        var loaded = await repository.GetByIdAsync(Guid.NewGuid(), CancellationToken);

        // Assert
        Assert.Null(loaded);
    }

    [Fact]
    public async Task GetByIdUntrackedAsync_Existing_ReturnsDetachedRoot()
    {
        // Arrange
        var product = await SeedProductAsync("Mouse");
        await using var context = _database.CreateContext();
        var repository = new ProductRepository(context);

        // Act
        var loaded = await repository.GetByIdUntrackedAsync(product.Id, CancellationToken);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("Mouse", loaded.Name);
        Assert.Equal(EntityState.Detached, context.Entry(loaded).State);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetByIdUntrackedAsync_DatabaseGeneratedIntId_ReturnsRoot()
    {
        // Arrange
        var category = await SeedCategoryAsync("Peripherals");
        await using var context = _database.CreateContext();
        var repository = new CategoryRepository(context);

        // Act
        var loaded = await repository.GetByIdUntrackedAsync(category.Id, CancellationToken);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("Peripherals", loaded.Name);
    }

    [Fact]
    public async Task GetByIdUntrackedAsync_Missing_ReturnsNull()
    {
        // Arrange
        await using var context = _database.CreateContext();
        var repository = new CategoryRepository(context);

        // Act
        var loaded = await repository.GetByIdUntrackedAsync(404, CancellationToken);

        // Assert
        Assert.Null(loaded);
    }

    [Fact]
    public async Task AddAsync_NotSaved_PersistsNothing()
    {
        // Arrange
        var product = Product.Create("Monitor");

        await using (var context = _database.CreateContext())
        {
            var repository = new ProductRepository(context);

            // Act
            await repository.AddAsync(product, CancellationToken);

            Assert.Equal(EntityState.Added, context.Entry(product).State);
        }

        // Assert
        await using var verify = _database.CreateContext();
        Assert.False(await verify.Set<Product>().AnyAsync(CancellationToken));
    }

    [Fact]
    public async Task AddAsync_ThenSave_PersistsRootAndChildren()
    {
        // Arrange
        var product = Product.Create("Monitor");
        product.AddVariant("MON-24");
        product.AddVariant("MON-27");

        await using (var context = _database.CreateContext())
        {
            var repository = new ProductRepository(context);

            // Act
            await repository.AddAsync(product, CancellationToken);
            await context.SaveChangesAsync(CancellationToken);
        }

        // Assert
        await using var verify = _database.CreateContext();
        var saved = await new ProductRepository(verify).GetWithVariantsAsync(product.Id, CancellationToken);
        Assert.NotNull(saved);
        Assert.Equal(2, saved.Variants.Count);
    }

    [Fact]
    public async Task AddAsync_DatabaseGeneratedId_IdSetAfterSave()
    {
        // Arrange
        var category = new Category("Audio");
        await using var context = _database.CreateContext();
        var repository = new CategoryRepository(context);

        // Act
        await repository.AddAsync(category, CancellationToken);
        await context.SaveChangesAsync(CancellationToken);

        // Assert
        Assert.NotEqual(0, category.Id);
    }

    [Fact]
    public async Task Update_TrackedRootWithNewClientKeyedChild_InsertsChild()
    {
        // Arrange
        var product = await SeedProductAsync("Headset", "HS-1");

        await using (var context = _database.CreateContext())
        {
            var repository = new ProductRepository(context);
            var loaded = await repository.GetWithVariantsAsync(product.Id, CancellationToken);
            Assert.NotNull(loaded);

            loaded.Rename("Wireless headset");
            var added = loaded.AddVariant("HS-2");

            // Act
            repository.Update(loaded);
            await context.SaveChangesAsync(CancellationToken);

            Assert.Equal(EntityState.Unchanged, context.Entry(added).State);
        }

        // Assert
        await using var verify = _database.CreateContext();
        var saved = await new ProductRepository(verify).GetWithVariantsAsync(product.Id, CancellationToken);
        Assert.NotNull(saved);
        Assert.Equal("Wireless headset", saved.Name);
        Assert.Equal(["HS-1", "HS-2"], saved.Variants.Select(variant => variant.Sku).Order());
    }

    [Fact]
    public async Task Update_TrackedRootWithNewGrandchildAndNewChildGraph_InsertsThem()
    {
        // Arrange
        var product = await SeedProductAsync("Cable", "CBL-1");

        await using (var context = _database.CreateContext())
        {
            var repository = new ProductRepository(context);
            var loaded = await repository.GetWithVariantsAsync(product.Id, CancellationToken);
            Assert.NotNull(loaded);

            loaded.Variants.Single().AddBarcode("0001");
            loaded.AddVariant("CBL-2").AddBarcode("0002");

            // Act
            repository.Update(loaded);
            await context.SaveChangesAsync(CancellationToken);
        }

        // Assert
        await using var verify = _database.CreateContext();
        Assert.Equal(["0001", "0002"], await verify.Set<Barcode>().Select(barcode => barcode.Code).Order().ToListAsync(CancellationToken));
    }

    [Fact]
    public async Task Update_TrackedRootWithRemovedChild_DeletesChild()
    {
        // Arrange
        var product = await SeedProductAsync("Tablet", "TAB-64", "TAB-128");

        await using (var context = _database.CreateContext())
        {
            var repository = new ProductRepository(context);
            var loaded = await repository.GetWithVariantsAsync(product.Id, CancellationToken);
            Assert.NotNull(loaded);

            loaded.RemoveVariant("TAB-64");
            loaded.AddVariant("TAB-256");

            // Act
            repository.Update(loaded);
            await context.SaveChangesAsync(CancellationToken);
        }

        // Assert
        await using var verify = _database.CreateContext();
        Assert.Equal(["TAB-128", "TAB-256"], await verify.Set<ProductVariant>().Select(variant => variant.Sku).Order().ToListAsync(CancellationToken));
    }

    [Fact]
    public async Task Update_TrackedRoot_KeepsChangeDetectionSetting()
    {
        // Arrange
        var product = await SeedProductAsync("Charger");
        await using var context = _database.CreateContext();
        var repository = new ProductRepository(context);
        var loaded = await repository.GetByIdAsync(product.Id, CancellationToken);
        Assert.NotNull(loaded);

        // Act
        repository.Update(loaded);

        // Assert
        Assert.True(context.ChangeTracker.AutoDetectChangesEnabled);
    }

    [Fact]
    public async Task Update_TrackedRoot_LeavesItsStateToChangeTracking()
    {
        // Arrange
        var product = await SeedProductAsync("Webcam");
        await using var context = _database.CreateContext();
        var repository = new ProductRepository(context);
        var loaded = await repository.GetByIdAsync(product.Id, CancellationToken);
        Assert.NotNull(loaded);

        // Act
        repository.Update(loaded);

        // Assert
        Assert.Equal(EntityState.Unchanged, context.Entry(loaded).State);
    }

    [Fact]
    public async Task Update_DetachedRoot_SavesChanges()
    {
        // Arrange
        var category = await SeedCategoryAsync("Storage");

        await using (var context = _database.CreateContext())
        {
            var repository = new CategoryRepository(context);
            var loaded = await repository.GetByIdUntrackedAsync(category.Id, CancellationToken);
            Assert.NotNull(loaded);
            loaded.Rename("Drives");

            // Act
            repository.Update(loaded);
            await context.SaveChangesAsync(CancellationToken);
        }

        // Assert
        await using var verify = _database.CreateContext();
        var saved = await verify.Set<Category>().SingleAsync(CancellationToken);
        Assert.Equal("Drives", saved.Name);
    }

    [Fact]
    public async Task Remove_ThenSave_DeletesRootAndChildren()
    {
        // Arrange
        var product = await SeedProductAsync("Speaker", "SPK-1", "SPK-2");

        await using (var context = _database.CreateContext())
        {
            var repository = new ProductRepository(context);
            var loaded = await repository.GetWithVariantsAsync(product.Id, CancellationToken);
            Assert.NotNull(loaded);

            // Act
            repository.Remove(loaded);
            await context.SaveChangesAsync(CancellationToken);
        }

        // Assert
        await using var verify = _database.CreateContext();
        Assert.False(await verify.Set<Product>().AnyAsync(CancellationToken));
        Assert.False(await verify.Set<ProductVariant>().AnyAsync(CancellationToken));
    }

    [Fact]
    public async Task Remove_NotSaved_DeletesNothing()
    {
        // Arrange
        var product = await SeedProductAsync("Microphone");

        await using (var context = _database.CreateContext())
        {
            var repository = new ProductRepository(context);
            var loaded = await repository.GetByIdAsync(product.Id, CancellationToken);
            Assert.NotNull(loaded);

            // Act
            repository.Remove(loaded);
        }

        // Assert
        await using var verify = _database.CreateContext();
        Assert.True(await verify.Set<Product>().AnyAsync(CancellationToken));
    }

    [Fact]
    public async Task Members_NullAggregate_Throw()
    {
        // Arrange
        await using var context = _database.CreateContext();
        var repository = new ProductRepository(context);

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.AddAsync(null!, CancellationToken));
        Assert.Throws<ArgumentNullException>(() => repository.Update(null!));
        Assert.Throws<ArgumentNullException>(() => repository.Remove(null!));
    }

    [Fact]
    public void Constructor_NullContext_Throws()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new CategoryRepository(null!));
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
