using Arcanic.Repository.Abstractions;
using Arcanic.Repository.EntityFrameworkCore.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.EntityFrameworkCore.Tests;

public sealed class UnitOfWorkTests : IDisposable
{
    private readonly SqliteDatabase _database = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task SaveChangesAsync_ChangesInTwoRepositories_SavesBoth()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var products = scope.ServiceProvider.GetRequiredService<IProductRepository>();
        var categories = scope.ServiceProvider.GetRequiredService<IRepository<Category, int>>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var product = Product.Create("Laptop");
        product.AddVariant("LAP-13");
        await products.AddAsync(product, CancellationToken);
        await categories.AddAsync(new Category("Computers"), CancellationToken);

        // Act
        var written = await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        Assert.Equal(3, written);
        await using var verify = _database.CreateContext();
        Assert.Equal(1, await verify.Set<Product>().CountAsync(CancellationToken));
        Assert.Equal(1, await verify.Set<ProductVariant>().CountAsync(CancellationToken));
        Assert.Equal(1, await verify.Set<Category>().CountAsync(CancellationToken));
    }

    [Fact]
    public async Task SaveChangesAsync_OneChangeFails_SavesNothing()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var products = scope.ServiceProvider.GetRequiredService<IProductRepository>();
        var categories = scope.ServiceProvider.GetRequiredService<IRepository<Category, int>>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await categories.AddAsync(new Category("Tablets"), CancellationToken);
        // Name is required: this insert fails, after the category's in the same transaction.
        await products.AddAsync(CreateProductWithoutName(), CancellationToken);

        // Act & Assert
        await Assert.ThrowsAsync<DbUpdateException>(() => unitOfWork.SaveChangesAsync(CancellationToken));

        await using var verify = _database.CreateContext();
        Assert.False(await verify.Set<Category>().AnyAsync(CancellationToken));
    }

    [Fact]
    public async Task SaveChangesAsync_NothingStaged_ReturnsZero()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        var written = await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        Assert.Equal(0, written);
    }

    [Fact]
    public async Task SaveChangesAsync_OtherScope_DoesNotSaveThisScopesChanges()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var staging = provider.CreateAsyncScope();
        await using var saving = provider.CreateAsyncScope();
        var categories = staging.ServiceProvider.GetRequiredService<IRepository<Category, int>>();
        await categories.AddAsync(new Category("Phones"), CancellationToken);

        // Act
        var written = await saving.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken);

        // Assert
        Assert.Equal(0, written);
    }

    [Fact]
    public async Task CommitTransactionAsync_TwoSaves_CommitsBoth()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var categories = unitOfWork.GetRepository<IRepository<Category, int>>();
        await unitOfWork.BeginTransactionAsync(CancellationToken);
        await categories.AddAsync(new Category("Phones"), CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);
        await categories.AddAsync(new Category("Tablets"), CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);
        var activeBeforeCommit = unitOfWork.HasActiveTransaction;

        // Act
        await unitOfWork.CommitTransactionAsync(CancellationToken);

        // Assert
        Assert.True(activeBeforeCommit);
        Assert.False(unitOfWork.HasActiveTransaction);
        await using var verify = _database.CreateContext();
        Assert.Equal(2, await verify.Set<Category>().CountAsync(CancellationToken));
    }

    [Fact]
    public async Task RollbackTransactionAsync_AfterASave_UndoesItAndDiscardsWhatIsStaged()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var categories = unitOfWork.GetRepository<IRepository<Category, int>>();
        await unitOfWork.BeginTransactionAsync(CancellationToken);
        await categories.AddAsync(new Category("Phones"), CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);
        await categories.AddAsync(new Category("Tablets"), CancellationToken);

        // Act
        await unitOfWork.RollbackTransactionAsync(CancellationToken);
        var writtenAfterRollback = await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        Assert.False(unitOfWork.HasActiveTransaction);
        Assert.Equal(0, writtenAfterRollback);
        await using var verify = _database.CreateContext();
        Assert.False(await verify.Set<Category>().AnyAsync(CancellationToken));
    }

    [Fact]
    public async Task Scope_DisposedWithTheTransactionOpen_RollsItBack()
    {
        // Arrange
        await using var provider = BuildProvider();

        // Act
        await using (var scope = provider.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await unitOfWork.BeginTransactionAsync(CancellationToken);
            await unitOfWork.GetRepository<IRepository<Category, int>>().AddAsync(new Category("Phones"), CancellationToken);
            await unitOfWork.SaveChangesAsync(CancellationToken);
        }

        // Assert
        await using var verify = _database.CreateContext();
        Assert.False(await verify.Set<Category>().AnyAsync(CancellationToken));
    }

    [Fact]
    public async Task CommitTransactionAsync_TransactionBegunOnTheDbContext_CommitsIt()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await scope.ServiceProvider.GetRequiredService<ShopDbContext>().Database.BeginTransactionAsync(CancellationToken);
        await unitOfWork.GetRepository<IRepository<Category, int>>().AddAsync(new Category("Phones"), CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);
        var activeBeforeCommit = unitOfWork.HasActiveTransaction;

        // Act
        await unitOfWork.CommitTransactionAsync(CancellationToken);

        // Assert
        Assert.True(activeBeforeCommit);
        await using var verify = _database.CreateContext();
        Assert.Equal(1, await verify.Set<Category>().CountAsync(CancellationToken));
    }

    [Fact]
    public async Task BeginTransactionAsync_TransactionAlreadyOpen_ThrowsNamingTheFix()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(CancellationToken);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.BeginTransactionAsync(CancellationToken));

        // Assert
        Assert.Contains("CommitTransactionAsync", exception.Message, StringComparison.Ordinal);
        Assert.True(unitOfWork.HasActiveTransaction);
    }

    [Fact]
    public async Task CommitAndRollback_NoTransactionOpen_ThrowNamingTheFix()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        var commit = await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.CommitTransactionAsync(CancellationToken));
        var rollback = await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.RollbackTransactionAsync(CancellationToken));

        // Assert
        Assert.Contains("BeginTransactionAsync", commit.Message, StringComparison.Ordinal);
        Assert.Contains("BeginTransactionAsync", rollback.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetRepository_RegisteredRepositories_SaveThroughTheUnitOfWork()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        var products = unitOfWork.GetRepository<IProductRepository>();
        var categories = unitOfWork.GetRepository<IRepository<Category, int>>();
        await products.AddAsync(Product.Create("Router"), CancellationToken);
        await categories.AddAsync(new Category("Networking"), CancellationToken);
        var written = await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        Assert.Equal(2, written);
    }

    [Fact]
    public async Task GetRepository_ReadRepository_ReadsWhatWasSaved()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var product = Product.Create("Switch");
        await unitOfWork.GetRepository<IProductRepository>().AddAsync(product, CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);

        // Act
        var productReadRepository = unitOfWork.GetRepository<IProductReadRepository>();
        var exists = await productReadRepository.ExistsAsync(product.Id, CancellationToken);
        var count = await unitOfWork.GetRepository<IReadRepository<Product, Guid>>().CountAsync(CancellationToken);

        // Assert
        Assert.True(exists);
        Assert.Equal(1, count);
        Assert.Same(productReadRepository, scope.ServiceProvider.GetRequiredService<IProductReadRepository>());
    }

    [Fact]
    public async Task GetRepository_SameScope_ReturnsTheScopesInstance()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        var first = unitOfWork.GetRepository<IProductRepository>();
        var second = unitOfWork.GetRepository<IRepository<Product, Guid>>();
        var injected = scope.ServiceProvider.GetRequiredService<IProductRepository>();

        // Assert
        Assert.Same(first, second);
        Assert.Same(first, injected);
    }

    [Fact]
    public async Task GetRepository_OtherScope_ReturnsThatScopesInstance()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();

        // Act
        var fromFirst = first.ServiceProvider.GetRequiredService<IUnitOfWork>().GetRepository<IProductRepository>();
        var fromSecond = second.ServiceProvider.GetRequiredService<IUnitOfWork>().GetRepository<IProductRepository>();

        // Assert
        Assert.NotSame(fromFirst, fromSecond);
    }

    [Fact]
    public async Task GetRepository_NotRegistered_ThrowsNamingTheFix()
    {
        // Arrange
        var services = _database.CreateServices();
        services.AddArcanicRepository<ShopDbContext>(configuration => configuration.IncludeInternalTypes = false)
            .AddRepositoriesFromAssemblyContaining<UnitOfWorkTests>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        var exception = Assert.Throws<InvalidOperationException>(unitOfWork.GetRepository<IProductRepository>);

        // Assert
        Assert.Contains(nameof(IProductRepository), exception.Message);
        Assert.Contains("AddRepositoriesFromAssembly", exception.Message);
    }

    private ServiceProvider BuildProvider()
    {
        var services = _database.CreateServices();
        services.AddArcanicRepository<ShopDbContext>().AddRepositoriesFromAssemblyContaining<UnitOfWorkTests>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static Product CreateProductWithoutName()
    {
        var product = Product.Create("placeholder");
        product.Rename(null!);
        return product;
    }
}
