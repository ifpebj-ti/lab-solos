using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Moq;

namespace Tests.Services;

public sealed class ProductLifecycleServiceTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 30, 16, 45, 0, TimeSpan.Zero);

    [Fact]
    public async Task DeleteReturnsNotFoundAndRollsBackWhenProductDoesNotExist()
    {
        await using var context = CreateContext();
        var unitOfWork = CreateUnitOfWork(out var transaction);
        var service = CreateService(context, unitOfWork.Object);

        var result = await service.DeleteAsync(404);

        Assert.Equal(ProductLifecycleResult.NotFound(), result);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Never);
        transaction.Verify(item => item.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteConflictsWhenProductStillHasLoanReference()
    {
        await using var context = CreateContext();
        var product = Product(11);
        var requester = User(31);
        var loan = Loan(41, requester);
        var link = new ProdutoEmprestado
        {
            EmprestimoId = loan.Id,
            Emprestimo = loan,
            ProdutoId = product.Id,
            Produto = product,
            Quantidade = 1
        };
        loan.Produtos.Add(link);
        product.ProdutoEmprestado.Add(link);
        context.AddRange(requester, loan, product);
        await context.SaveChangesAsync();

        var unitOfWork = CreateUnitOfWork(out _);
        var result = await CreateService(context, unitOfWork.Object).DeleteAsync(product.Id);

        Assert.Equal(ProductLifecycleResult.Conflict("product_has_dependencies"), result);
        Assert.True(await context.Produtos.AnyAsync(item => item.Id == product.Id));
        unitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task DeleteConflictsWhenProductHasStockMovement()
    {
        await using var context = CreateContext();
        var product = Product(12);
        var actor = User(32);
        var requester = User(33);
        var loan = Loan(42, requester);
        context.AddRange(product, actor, requester, loan);
        context.MovimentacoesEstoque.Add(new MovimentacaoEstoque
        {
            EmprestimoId = loan.Id,
            Emprestimo = loan,
            ProdutoId = product.Id,
            Produto = product,
            Quantidade = 1,
            Instante = FixedNow.UtcDateTime,
            AtorId = actor.Id,
            Ator = actor,
            Tipo = TipoMovimentacaoEstoque.SaidaEmprestimo
        });
        await context.SaveChangesAsync();

        var unitOfWork = CreateUnitOfWork(out _);
        var result = await CreateService(context, unitOfWork.Object).DeleteAsync(product.Id);

        Assert.Equal(ProductLifecycleResult.Conflict("product_has_dependencies"), result);
        Assert.True(await context.Produtos.AnyAsync(item => item.Id == product.Id));
        unitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task DeleteConflictsWhenProductStillBelongsToLot()
    {
        await using var context = CreateContext();
        context.Produtos.Add(Product(13, lotId: 99));
        await context.SaveChangesAsync();
        var unitOfWork = CreateUnitOfWork(out _);

        var result = await CreateService(context, unitOfWork.Object).DeleteAsync(13);

        Assert.Equal(ProductLifecycleResult.Conflict("product_has_dependencies"), result);
        Assert.True(await context.Produtos.AnyAsync(item => item.Id == 13));
        unitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task DeleteRemovesProductWithoutDependenciesAndCommits()
    {
        await using var context = CreateContext();
        var product = Product(14);
        context.Produtos.Add(product);
        await context.SaveChangesAsync();
        var unitOfWork = CreateUnitOfWork(out var transaction);

        var result = await CreateService(context, unitOfWork.Object).DeleteAsync(14);

        Assert.Equal(ProductLifecycleResult.Success(), result);
        Assert.Equal(EntityState.Deleted, context.Entry(product).State);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Once);
        transaction.Verify(item => item.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeactivateReturnsNotFoundForUnknownProduct()
    {
        await using var context = CreateContext();
        var unitOfWork = CreateUnitOfWork(out _);

        var result = await CreateService(context, unitOfWork.Object).DeactivateAsync(404);

        Assert.Equal(ProductLifecycleResult.NotFound(), result);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task DeactivateConflictsWhenProductIsAlreadyInactive()
    {
        await using var context = CreateContext();
        context.Produtos.Add(Product(15, deactivated: true));
        await context.SaveChangesAsync();
        var unitOfWork = CreateUnitOfWork(out _);

        var result = await CreateService(context, unitOfWork.Object).DeactivateAsync(15);

        Assert.Equal(ProductLifecycleResult.Conflict("product_already_deactivated"), result);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task DeactivateChangesFlagAndModificationTime()
    {
        await using var context = CreateContext();
        context.Produtos.Add(Product(16));
        await context.SaveChangesAsync();
        var unitOfWork = CreateUnitOfWork(out _);

        var result = await CreateService(context, unitOfWork.Object).DeactivateAsync(16);

        Assert.Equal(ProductLifecycleResult.Success(), result);
        var saved = await context.Produtos.SingleAsync(item => item.Id == 16);
        Assert.True(saved.Desativado);
        Assert.Equal(FixedNow.UtcDateTime, saved.UltimaModificacao);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task ReactivateConflictsWhenProductIsAlreadyActive()
    {
        await using var context = CreateContext();
        context.Produtos.Add(Product(17));
        await context.SaveChangesAsync();
        var unitOfWork = CreateUnitOfWork(out _);

        var result = await CreateService(context, unitOfWork.Object).ReactivateAsync(17);

        Assert.Equal(ProductLifecycleResult.Conflict("product_already_active"), result);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task ReactivateChangesFlagAndModificationTime()
    {
        await using var context = CreateContext();
        context.Produtos.Add(Product(18, deactivated: true));
        await context.SaveChangesAsync();
        var unitOfWork = CreateUnitOfWork(out _);

        var result = await CreateService(context, unitOfWork.Object).ReactivateAsync(18);

        Assert.Equal(ProductLifecycleResult.Success(), result);
        var saved = await context.Produtos.SingleAsync(item => item.Id == 18);
        Assert.False(saved.Desativado);
        Assert.Equal(FixedNow.UtcDateTime, saved.UltimaModificacao);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task CommitFailureRollsBackAndPropagates()
    {
        await using var context = CreateContext();
        context.Produtos.Add(Product(19));
        await context.SaveChangesAsync();
        var unitOfWork = CreateUnitOfWork(out var transaction);
        unitOfWork.Setup(item => item.CommitAsync()).ThrowsAsync(new InvalidOperationException("synthetic commit failure"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateService(context, unitOfWork.Object).DeactivateAsync(19));

        Assert.Equal("synthetic commit failure", error.Message);
        transaction.Verify(item => item.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private static ProductLifecycleService CreateService(AppDbContext context, IUnitOfWork unitOfWork) =>
        new(context, unitOfWork, new FixedTimeProvider(FixedNow));

    private static AppDbContext CreateContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ProductLifecycleServiceTests-{Guid.NewGuid():N}")
            .Options);

    private static Mock<IUnitOfWork> CreateUnitOfWork(out Mock<IDbContextTransaction> transaction)
    {
        transaction = new Mock<IDbContextTransaction>();
        transaction.Setup(item => item.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        transaction.Setup(item => item.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(item => item.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction.Object);
        unitOfWork.Setup(item => item.LockProductsForMutationAsync(
                It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        unitOfWork.Setup(item => item.CommitAsync()).Returns(Task.CompletedTask);
        return unitOfWork;
    }

    private static Produto Product(int id, int? lotId = null, bool deactivated = false) => new()
    {
        Id = id,
        NomeProduto = $"Produto sintético {id}",
        Quantidade = 4,
        QuantidadeMinima = 1,
        Status = StatusProduto.Disponivel,
        Desativado = deactivated,
        LoteId = lotId
    };

    private static Usuario User(int id) => new()
    {
        Id = id,
        NomeCompleto = $"Usuário sintético {id}",
        Email = $"user-{id}@example.test",
        SenhaHash = "hash-synthetic",
        Status = StatusUsuario.Habilitado
    };

    private static Emprestimo Loan(int id, Usuario requester) => new()
    {
        Id = id,
        SolicitanteId = requester.Id,
        Solicitante = requester,
        DataRealizacao = FixedNow.UtcDateTime,
        Status = StatusEmprestimo.Aprovado
    };

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
