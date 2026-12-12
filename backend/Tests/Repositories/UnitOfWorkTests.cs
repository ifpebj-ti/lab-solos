using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Repositories;
using Microsoft.EntityFrameworkCore;
using Tests.Infrastructure;

namespace Tests.Repositories;

public sealed class UnitOfWorkRepositoryCacheTests
{
    [Fact]
    public void EachRepositoryIsCreatedOnceAndReusedByTheSameUnitOfWork()
    {
        using var unitOfWork = new UnitOfWork(CreateInMemoryContext());

        Assert.Same(unitOfWork.AcademicoRepository, unitOfWork.AcademicoRepository);
        Assert.Same(unitOfWork.AdministradorRepository, unitOfWork.AdministradorRepository);
        Assert.Same(unitOfWork.DependenteRepository, unitOfWork.DependenteRepository);
        Assert.Same(unitOfWork.EmprestimoRepository, unitOfWork.EmprestimoRepository);
        Assert.Same(unitOfWork.ProdutoEmprestadoRepository, unitOfWork.ProdutoEmprestadoRepository);
        Assert.Same(unitOfWork.LoteRepository, unitOfWork.LoteRepository);
        Assert.Same(unitOfWork.ProdutoRepository, unitOfWork.ProdutoRepository);
        Assert.Same(unitOfWork.QuimicoRepository, unitOfWork.QuimicoRepository);
        Assert.Same(unitOfWork.UsuarioRepository, unitOfWork.UsuarioRepository);
        Assert.Same(unitOfWork.VidrariaRepository, unitOfWork.VidrariaRepository);
        Assert.Same(unitOfWork.NotificacaoRepository, unitOfWork.NotificacaoRepository);
        Assert.Same(unitOfWork.LogAuditoriaRepository, unitOfWork.LogAuditoriaRepository);
    }

    [Fact]
    public async Task LockingAnEmptyProductSetReturnsWithoutQueryingTheDatabase()
    {
        using var unitOfWork = new UnitOfWork(CreateInMemoryContext());

        await unitOfWork.LockProductsForMutationAsync([]);
    }

    [Fact]
    public async Task DisposeReleasesTheUnderlyingContext()
    {
        var context = CreateInMemoryContext();
        var unitOfWork = new UnitOfWork(context);

        unitOfWork.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => context.Produtos.ToListAsync());
    }

    private static AppDbContext CreateInMemoryContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase($"unit-of-work-{Guid.NewGuid():N}")
        .Options);
}

[Collection(RepositoryPostgreSqlGroup.Name)]
public sealed class UnitOfWorkProductLockTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    public Task InitializeAsync() => RepositoryDatabase.ResetAsync(database);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task LockProductsForMutationHoldsRowLocksForDistinctProductsUntilTheTransactionEnds()
    {
        var first = await RepositoryDatabase.AddProductAsync(database, "Synthetic lock A");
        var second = await RepositoryDatabase.AddProductAsync(database, "Synthetic lock B");
        var untouched = await RepositoryDatabase.AddProductAsync(database, "Synthetic lock C");
        await using var context = RepositoryDatabase.CreateContext(database);
        var unitOfWork = new UnitOfWork(context);

        await using (var transaction = await unitOfWork.BeginTransactionAsync())
        {
            await unitOfWork.LockProductsForMutationAsync([second, first, second]);

            Assert.Equal(new[] { first, second }, context.Produtos.Local.Select(product => product.Id).Order());
            Assert.Equal("55P03", await RepositoryDatabase.TryLockProductFromAnotherConnectionAsync(database, first));
            Assert.Equal("55P03", await RepositoryDatabase.TryLockProductFromAnotherConnectionAsync(database, second));
            Assert.Null(await RepositoryDatabase.TryLockProductFromAnotherConnectionAsync(database, untouched));
            await transaction.RollbackAsync();
        }

        Assert.Null(await RepositoryDatabase.TryLockProductFromAnotherConnectionAsync(database, first));
    }
}
