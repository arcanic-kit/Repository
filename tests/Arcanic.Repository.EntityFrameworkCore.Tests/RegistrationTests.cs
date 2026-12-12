using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Configuration;
using Arcanic.Repository.EntityFrameworkCore.Tests.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.EntityFrameworkCore.Tests;

public sealed class RegistrationTests : IDisposable
{
    private readonly SqliteDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void AddArcanicRepository_Default_RegistersScopedUnitOfWork()
    {
        // Arrange
        var services = _database.CreateServices();

        // Act
        services.AddArcanicRepository<ShopDbContext>();

        // Assert
        var descriptor = Assert.Single(services, service => service.ServiceType == typeof(IUnitOfWork));
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
    }

    [Fact]
    public void AddArcanicRepository_CalledTwice_RegistersOneUnitOfWork()
    {
        // Arrange
        var services = _database.CreateServices();

        // Act
        services.AddArcanicRepository<ShopDbContext>();
        services.AddArcanicRepository<ShopDbContext>();

        // Assert
        Assert.Single(services, service => service.ServiceType == typeof(IUnitOfWork));
    }

    [Fact]
    public void AddArcanicRepository_ConfigureAction_AppliesConfiguration()
    {
        // Arrange
        var services = _database.CreateServices();

        // Act
        var builder = services.AddArcanicRepository<ShopDbContext>(configuration =>
        {
            configuration.RepositoryLifetime = ServiceLifetime.Transient;
            configuration.IncludeInternalTypes = false;
        });

        // Assert
        Assert.Same(services, builder.Services);
        Assert.Equal(ServiceLifetime.Transient, builder.Configuration.RepositoryLifetime);
        Assert.False(builder.Configuration.IncludeInternalTypes);
    }

    [Fact]
    public void AddArcanicRepository_SingletonLifetime_Throws()
    {
        // Arrange
        var services = _database.CreateServices();

        // Act
        var exception = Assert.Throws<InvalidOperationException>(() =>
            services.AddArcanicRepository<ShopDbContext>(configuration => configuration.RepositoryLifetime = ServiceLifetime.Singleton));

        // Assert
        Assert.Contains("Scoped or Transient", exception.Message);
    }

    [Fact]
    public void AddArcanicRepository_UndefinedLifetime_Throws()
    {
        // Arrange
        var services = _database.CreateServices();

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() =>
            services.AddArcanicRepository<ShopDbContext>(configuration => configuration.RepositoryLifetime = (ServiceLifetime)42));
    }

    [Fact]
    public void AddArcanicRepository_NullArguments_Throw()
    {
        // Arrange
        var services = _database.CreateServices();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).AddArcanicRepository<ShopDbContext>());
        Assert.Throws<ArgumentNullException>(() => services.AddArcanicRepository<ShopDbContext>((Action<ArcanicRepositoryConfiguration>)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddArcanicRepository<ShopDbContext>((ArcanicRepositoryConfiguration)null!));
    }

    [Fact]
    public void AddRepositoriesFromAssembly_Default_RegistersRepositoriesAsTheirInterfaces()
    {
        // Arrange
        var services = _database.CreateServices();

        // Act
        services.AddArcanicRepository<ShopDbContext>().AddRepositoriesFromAssembly(typeof(RegistrationTests).Assembly);

        // Assert
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<ProductRepository>(scope.ServiceProvider.GetRequiredService<IProductRepository>());
        Assert.IsType<ProductRepository>(scope.ServiceProvider.GetRequiredService<IRepository<Product, Guid>>());
        Assert.IsType<CategoryRepository>(scope.ServiceProvider.GetRequiredService<IRepository<Category, int>>());
        Assert.IsType<ProductReadRepository>(scope.ServiceProvider.GetRequiredService<IProductReadRepository>());
        Assert.IsType<ProductReadRepository>(scope.ServiceProvider.GetRequiredService<IReadRepository<Product, Guid>>());
        Assert.IsType<CategoryReadRepository>(scope.ServiceProvider.GetRequiredService<IReadRepository<Category, int>>());
        Assert.DoesNotContain(services, service => service.ServiceType == typeof(IRepository));
        Assert.DoesNotContain(services, service => service.ServiceType == typeof(AbstractCategoryRepository));
        Assert.DoesNotContain(services, service => service.ServiceType == typeof(NotARepository));
    }

    [Fact]
    public void AddRepositoriesFromAssembly_Scoped_SharesOneInstancePerScope()
    {
        // Arrange
        var services = _database.CreateServices();
        services.AddArcanicRepository<ShopDbContext>().AddRepositoriesFromAssemblyContaining<RegistrationTests>();
        using var provider = services.BuildServiceProvider();

        // Act
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var byInterface = first.ServiceProvider.GetRequiredService<IProductRepository>();
        var byRepositoryInterface = first.ServiceProvider.GetRequiredService<IRepository<Product, Guid>>();
        var byClass = first.ServiceProvider.GetRequiredService<ProductRepository>();
        var otherScope = second.ServiceProvider.GetRequiredService<IProductRepository>();

        // Assert
        Assert.Same(byInterface, byRepositoryInterface);
        Assert.Same(byInterface, byClass);
        Assert.NotSame(byInterface, otherScope);
    }

    [Fact]
    public void AddRepositoriesFromAssembly_Transient_CreatesEachTime()
    {
        // Arrange
        var services = _database.CreateServices();
        services.AddArcanicRepository<ShopDbContext>(configuration => configuration.RepositoryLifetime = ServiceLifetime.Transient)
            .AddRepositoriesFromAssemblyContaining(typeof(RegistrationTests));
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Act
        var first = scope.ServiceProvider.GetRequiredService<IProductRepository>();
        var second = scope.ServiceProvider.GetRequiredService<IProductRepository>();

        // Assert
        Assert.NotSame(first, second);
        Assert.All(
            services.Where(service => service.ServiceType == typeof(IProductRepository) || service.ServiceType == typeof(ProductRepository)),
            service => Assert.Equal(ServiceLifetime.Transient, service.Lifetime));
    }

    [Fact]
    public void AddRepositoriesFromAssembly_InternalTypesExcluded_SkipsInternalRepositories()
    {
        // Arrange
        var services = _database.CreateServices();

        // Act
        services.AddArcanicRepository<ShopDbContext>(configuration => configuration.IncludeInternalTypes = false)
            .AddRepositoriesFromAssemblies([typeof(RegistrationTests).Assembly]);

        // Assert
        Assert.DoesNotContain(services, service => service.ServiceType == typeof(IProductRepository));
        Assert.DoesNotContain(services, service => service.ServiceType == typeof(IProductReadRepository));
        Assert.Contains(services, service => service.ServiceType == typeof(IRepository<Category, int>));
        Assert.Contains(services, service => service.ServiceType == typeof(IReadRepository<Category, int>));
    }

    [Fact]
    public void AddRepositoriesFromAssembly_CalledTwice_RegistersEachServiceOnce()
    {
        // Arrange
        var services = _database.CreateServices();
        var builder = services.AddArcanicRepository<ShopDbContext>();

        // Act
        builder.AddRepositoriesFromAssembly(typeof(RegistrationTests).Assembly);
        builder.AddRepositoriesFromAssembly(typeof(RegistrationTests).Assembly);

        // Assert
        Assert.Single(services, service => service.ServiceType == typeof(IProductRepository));
        Assert.Single(services, service => service.ServiceType == typeof(ProductRepository));
        Assert.Single(services, service => service.ServiceType == typeof(IRepository<Category, int>));
    }

    [Fact]
    public void AddRepository_RepositoryClass_RegistersItAndItsInterfaces()
    {
        // Arrange
        var services = _database.CreateServices();

        // Act
        services.AddArcanicRepository<ShopDbContext>().AddRepository<ProductRepository>().AddRepository<ProductRepository>();

        // Assert
        Assert.Single(services, service => service.ServiceType == typeof(ProductRepository));
        Assert.Single(services, service => service.ServiceType == typeof(IProductRepository));
        Assert.Single(services, service => service.ServiceType == typeof(IRepository<Product, Guid>));
        Assert.DoesNotContain(services, service => service.ServiceType == typeof(IRepository<Category, int>));
    }

    [Fact]
    public void AddRepository_ReadRepositoryClass_RegistersItAndItsInterfaces()
    {
        // Arrange
        var services = _database.CreateServices();

        // Act
        services.AddArcanicRepository<ShopDbContext>().AddRepository<ProductReadRepository>();

        // Assert
        Assert.Single(services, service => service.ServiceType == typeof(ProductReadRepository));
        Assert.Single(services, service => service.ServiceType == typeof(IProductReadRepository));
        Assert.Single(services, service => service.ServiceType == typeof(IReadRepository<Product, Guid>));
        Assert.DoesNotContain(services, service => service.ServiceType == typeof(IRepository<Product, Guid>));
    }

    [Fact]
    public void AddRepository_FirstRegistrationOfAnInterface_KeepsIt()
    {
        // Arrange
        var services = _database.CreateServices();

        // Act
        services.AddArcanicRepository<ShopDbContext>().AddRepository<CategoryRepository>().AddRepository<OtherCategoryRepository>();

        // Assert
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<CategoryRepository>(scope.ServiceProvider.GetRequiredService<IRepository<Category, int>>());
    }

    [Fact]
    public void AddRepository_NotARepository_Throws()
    {
        // Arrange
        var builder = _database.CreateServices().AddArcanicRepository<ShopDbContext>();

        // Act
        var exception = Assert.Throws<InvalidOperationException>(() => builder.AddRepository<NotARepository>());

        // Assert
        Assert.Contains("EfCoreRepository", exception.Message);
    }

    [Fact]
    public void AddRepository_AbstractClass_Throws()
    {
        // Arrange
        var builder = _database.CreateServices().AddArcanicRepository<ShopDbContext>();

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => builder.AddRepository<AbstractCategoryRepository>());
    }

    [Fact]
    public void BuilderExtensions_NullArguments_Throw()
    {
        // Arrange
        var builder = _database.CreateServices().AddArcanicRepository<ShopDbContext>();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => ((IArcanicRepositoryBuilder)null!).AddRepository<CategoryRepository>());
        Assert.Throws<ArgumentNullException>(() => ((IArcanicRepositoryBuilder)null!).AddRepositoriesFromAssembly(typeof(RegistrationTests).Assembly));
        Assert.Throws<ArgumentNullException>(() => builder.AddRepositoriesFromAssembly(null!));
        Assert.Throws<ArgumentNullException>(() => builder.AddRepositoriesFromAssemblies(null!));
        Assert.Throws<ArgumentNullException>(() => builder.AddRepositoriesFromAssemblyContaining(null!));
    }

    [Fact]
    public void DefaultArcanicRepositoryBuilder_NullArguments_Throw()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new DefaultArcanicRepositoryBuilder(null!, new ArcanicRepositoryConfiguration()));
        Assert.Throws<ArgumentNullException>(() => new DefaultArcanicRepositoryBuilder(new ServiceCollection(), null!));
    }

    private sealed class OtherCategoryRepository(ShopDbContext dbContext)
        : EfCoreRepository<ShopDbContext, Category, int>(dbContext);
}
