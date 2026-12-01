using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Moq;
using Npgsql;

namespace Tests.Services;

public sealed class LoanDecisionServiceTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 30, 16, 45, 0, TimeSpan.Zero);
    private static readonly int[] ExpectedProductIds = [2, 3, 4];
    private static readonly int[] ExpectedMovementQuantities = [4, 2, 1];

    [Fact]
    public async Task ApprovalDebitsAllProductsAndRecordsTheirMovementsInProductOrder()
    {
        var exhausted = Product(2, 4);
        var expired = Product(3, 10, expiration: new DateTime(2026, 11, 29));
        var available = Product(4, 4, expiration: new DateTime(2026, 12, 1));
        var loan = PendingLoan(Item(4, available, 1), Item(3, expired, 2), Item(2, exhausted, 4));
        var harness = CreateHarness(loan, ExpectedProductIds);
        await using var context = harness.Context;

        var result = await harness.Service.DecideAsync(loan.Id, actorId: 77, approve: true);

        Assert.Equal(LoanDecisionResult.Success(), result);
        Assert.Equal(StatusEmprestimo.Aprovado, loan.Status);
        Assert.Equal(77, loan.AprovadorId);
        Assert.Equal(FixedNow.UtcDateTime, loan.DataAprovacao);
        Assert.Equal(0, exhausted.Quantidade);
        Assert.Equal(StatusProduto.Esgotado, exhausted.Status);
        Assert.Equal(8, expired.Quantidade);
        Assert.Equal(StatusProduto.Vencido, expired.Status);
        Assert.Equal(3, available.Quantidade);
        Assert.Equal(StatusProduto.Disponivel, available.Status);
        Assert.All(loan.Produtos, item => Assert.Equal(FixedNow.UtcDateTime, item.Produto.UltimaModificacao));

        var movements = context.MovimentacoesEstoque.Local.OrderBy(item => item.ProdutoId).ToArray();
        Assert.Equal(ExpectedProductIds, movements.Select(item => item.ProdutoId).ToArray());
        Assert.Equal(ExpectedMovementQuantities, movements.Select(item => item.Quantidade).ToArray());
        Assert.All(movements, movement =>
        {
            Assert.Equal(loan.Id, movement.EmprestimoId);
            Assert.Equal(77, movement.AtorId);
            Assert.Equal(FixedNow.UtcDateTime, movement.Instante);
            Assert.Equal(TipoMovimentacaoEstoque.SaidaEmprestimo, movement.Tipo);
        });
        harness.ProductRepository.Verify(item => item.LockForLoanDecisionAsync(
            It.Is<IEnumerable<int>>(ids => ids.SequenceEqual(ExpectedProductIds)),
            It.IsAny<CancellationToken>()), Times.Once);
        harness.UnitOfWork.Verify(item => item.CommitAsync(), Times.Once);
        harness.Transaction.Verify(item => item.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RejectionRecordsApproverWithoutLockingOrChangingStock()
    {
        var product = Product(9, 6);
        var loan = PendingLoan(Item(9, product, 2));
        var harness = CreateHarness(loan);
        await using var context = harness.Context;

        var result = await harness.Service.DecideAsync(loan.Id, actorId: 88, approve: false);

        Assert.Equal(LoanDecisionResult.Success(), result);
        Assert.Equal(StatusEmprestimo.Rejeitado, loan.Status);
        Assert.Equal(88, loan.AprovadorId);
        Assert.Null(loan.DataAprovacao);
        Assert.Equal(6, product.Quantidade);
        Assert.Empty(context.MovimentacoesEstoque.Local);
        harness.LoanRepository.Verify(item => item.GetProductIdsForDecisionAsync(
            It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        harness.ProductRepository.Verify(item => item.LockForLoanDecisionAsync(
            It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()), Times.Never);
        harness.UnitOfWork.Verify(item => item.CommitAsync(), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingLoanRollsBackDecision(bool approve)
    {
        var harness = CreateHarness(loan: null, productIds: [12, 15]);
        await using var context = harness.Context;

        var result = await harness.Service.DecideAsync(404, actorId: 77, approve);

        Assert.Equal(LoanDecisionResult.NotFound(), result);
        harness.UnitOfWork.Verify(item => item.CommitAsync(), Times.Never);
        harness.Transaction.Verify(item => item.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        harness.ProductRepository.Verify(item => item.LockForLoanDecisionAsync(
            It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()), approve ? Times.Once : Times.Never);
    }

    [Theory]
    [InlineData(StatusEmprestimo.Aprovado, true, "loan_decision_already_recorded")]
    [InlineData(StatusEmprestimo.Aprovado, false, "loan_opposite_decision_recorded")]
    [InlineData(StatusEmprestimo.EmAndamento, true, "loan_decision_already_recorded")]
    [InlineData(StatusEmprestimo.Rejeitado, false, "loan_decision_already_recorded")]
    [InlineData(StatusEmprestimo.Rejeitado, true, "loan_opposite_decision_recorded")]
    public async Task RepeatedOrOppositeDecisionsReturnTheExistingDecisionConflict(
        StatusEmprestimo currentStatus,
        bool requestedApproval,
        string expectedCode)
    {
        var loan = PendingLoan();
        loan.Status = currentStatus;
        var harness = CreateHarness(loan);
        await using var context = harness.Context;

        var result = await harness.Service.DecideAsync(loan.Id, actorId: 77, requestedApproval);

        Assert.Equal(LoanDecisionResult.Conflict(expectedCode), result);
        harness.UnitOfWork.Verify(item => item.CommitAsync(), Times.Never);
        harness.Transaction.Verify(item => item.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ApprovalRejectsDeactivatedProductBeforeChangingAnyItem()
    {
        var available = Product(2, 10);
        var deactivated = Product(3, 10, deactivated: true);
        var loan = PendingLoan(Item(2, available, 2), Item(3, deactivated, 2));
        var harness = CreateHarness(loan);
        await using var context = harness.Context;

        var result = await harness.Service.DecideAsync(loan.Id, actorId: 77, approve: true);

        Assert.Equal(LoanDecisionResult.Conflict("loan_product_deactivated"), result);
        Assert.Equal(10, available.Quantidade);
        Assert.Equal(10, deactivated.Quantidade);
        Assert.Empty(context.MovimentacoesEstoque.Local);
        Assert.Equal(StatusEmprestimo.Pendente, loan.Status);
        harness.UnitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task ApprovalReportsInsufficientStockWithoutApplyingEarlierChanges()
    {
        var available = Product(2, 10);
        var insufficient = Product(3, 1);
        var loan = PendingLoan(Item(2, available, 2), Item(3, insufficient, 2));
        var harness = CreateHarness(loan);
        await using var context = harness.Context;

        var result = await harness.Service.DecideAsync(loan.Id, actorId: 77, approve: true);

        Assert.Equal(LoanDecisionResult.Conflict("loan_insufficient_stock"), result);
        Assert.Equal(10, available.Quantidade);
        Assert.Equal(1, insufficient.Quantidade);
        Assert.Empty(context.MovimentacoesEstoque.Local);
        harness.UnitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Theory]
    [InlineData(10f, 0)]
    [InlineData(float.NaN, 1)]
    [InlineData(33554432f, 1)]
    public async Task InvalidQuantityOrStockStateReturnsConcurrentConflict(float stock, int quantity)
    {
        var product = Product(5, stock);
        var loan = PendingLoan(Item(5, product, quantity));
        var harness = CreateHarness(loan);
        await using var context = harness.Context;

        var result = await harness.Service.DecideAsync(loan.Id, actorId: 77, approve: true);

        Assert.Equal(LoanDecisionResult.Conflict("loan_concurrent_conflict"), result);
        Assert.Empty(context.MovimentacoesEstoque.Local);
        harness.UnitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task ConcurrencyFailureDuringCommitBecomesAConflict()
    {
        var product = Product(5, 10);
        var loan = PendingLoan(Item(5, product, 2));
        var harness = CreateHarness(loan, commitFailure: new DbUpdateConcurrencyException("synthetic conflict"));
        await using var context = harness.Context;

        var result = await harness.Service.DecideAsync(loan.Id, actorId: 77, approve: true);

        Assert.Equal(LoanDecisionResult.Conflict("loan_concurrent_conflict"), result);
        harness.Transaction.Verify(item => item.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(PostgresErrorCodes.SerializationFailure)]
    [InlineData(PostgresErrorCodes.DeadlockDetected)]
    [InlineData(PostgresErrorCodes.UniqueViolation)]
    public async Task PostgreSqlConcurrencySqlStatesBecomeAConflict(string sqlState)
    {
        var loan = PendingLoan();
        var postgresFailure = PostgreSqlFailure(sqlState);
        var harness = CreateHarness(loan, commitFailure: postgresFailure);
        await using var context = harness.Context;

        var result = await harness.Service.DecideAsync(loan.Id, actorId: 77, approve: false);

        Assert.Equal(LoanDecisionResult.Conflict("loan_concurrent_conflict"), result);
        harness.Transaction.Verify(item => item.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(PostgresErrorCodes.SerializationFailure)]
    [InlineData(PostgresErrorCodes.DeadlockDetected)]
    [InlineData(PostgresErrorCodes.UniqueViolation)]
    public async Task PostgreSqlConcurrencyErrorsWrappedByEntityFrameworkBecomeAConflict(string sqlState)
    {
        var loan = PendingLoan();
        var databaseFailure = new DbUpdateException("synthetic database conflict", PostgreSqlFailure(sqlState));
        var harness = CreateHarness(loan, commitFailure: databaseFailure);
        await using var context = harness.Context;

        var result = await harness.Service.DecideAsync(loan.Id, actorId: 77, approve: false);

        Assert.Equal(LoanDecisionResult.Conflict("loan_concurrent_conflict"), result);
        harness.Transaction.Verify(item => item.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UnexpectedCommitFailureRollsBackAndPropagates()
    {
        var loan = PendingLoan();
        var harness = CreateHarness(loan, commitFailure: new InvalidOperationException("synthetic failure"));
        await using var context = harness.Context;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Service.DecideAsync(loan.Id, actorId: 77, approve: false));

        Assert.Equal("synthetic failure", error.Message);
        harness.Transaction.Verify(item => item.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private static DecisionHarness CreateHarness(
        Emprestimo? loan,
        int[]? productIds = null,
        Exception? commitFailure = null)
    {
        var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"LoanDecisionServiceTests-{Guid.NewGuid():N}")
            .Options);
        var transaction = new Mock<IDbContextTransaction>();
        transaction.Setup(item => item.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        transaction.Setup(item => item.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(item => item.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction.Object);
        unitOfWork.Setup(item => item.CommitAsync()).Returns(commitFailure is null
            ? Task.CompletedTask
            : Task.FromException(commitFailure));

        var loans = new Mock<IEmprestimoRepository>();
        loans.Setup(item => item.GetProductIdsForDecisionAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(productIds ?? loan?.Produtos.Select(item => item.ProdutoId).ToArray() ?? []);
        loans.Setup(item => item.LockForDecisionAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        loans.Setup(item => item.GetForDecisionAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(loan);

        var products = new Mock<IProdutoRepository>();
        products.Setup(item => item.LockForLoanDecisionAsync(
                It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Products:TimeZone"] = "UTC" })
            .Build();
        var timeProvider = new FixedTimeProvider(FixedNow);
        var civilDay = new ProductCivilDay(timeProvider, configuration);
        var service = new LoanDecisionService(
            unitOfWork.Object, loans.Object, products.Object, context, civilDay, timeProvider);
        return new DecisionHarness(context, service, unitOfWork, transaction, loans, products);
    }

    private static Emprestimo PendingLoan(params ProdutoEmprestado[] items)
    {
        var loan = new Emprestimo
        {
            Id = 44,
            SolicitanteId = 90,
            DataRealizacao = FixedNow.UtcDateTime.AddDays(-1),
            Status = StatusEmprestimo.Pendente,
            Produtos = items.ToList()
        };
        foreach (var item in items)
            item.Emprestimo = loan;
        return loan;
    }

    private static Produto Product(
        int id,
        float quantity,
        DateTime? expiration = null,
        bool deactivated = false) => new()
    {
        Id = id,
        NomeProduto = $"Produto de decisão {id}",
        Quantidade = quantity,
        QuantidadeMinima = 1,
        DataValidade = expiration,
        Status = StatusProduto.Disponivel,
        Desativado = deactivated
    };

    private static ProdutoEmprestado Item(int productId, Produto product, int quantity) => new()
    {
        ProdutoId = productId,
        Produto = product,
        Quantidade = quantity
    };

    private static PostgresException PostgreSqlFailure(string sqlState) =>
        new("synthetic PostgreSQL failure", "ERROR", "ERROR", sqlState);

    private sealed record DecisionHarness(
        AppDbContext Context,
        LoanDecisionService Service,
        Mock<IUnitOfWork> UnitOfWork,
        Mock<IDbContextTransaction> Transaction,
        Mock<IEmprestimoRepository> LoanRepository,
        Mock<IProdutoRepository> ProductRepository);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
