using System.Linq.Expressions;
using System.Security.Claims;
using AutoMapper;
using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.DTOs.Emprestimos;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Tests.Controllers;

public sealed class EmprestimosControllerValidationTests
{
    private static readonly int[] ExpectedLockedProductIds = [44];

    [Fact]
    public async Task CreationRequiresAnIdentifierClaim()
    {
        var harness = CreateHarness(Principal());

        var result = await harness.Controller.Adicionar(ValidRequest());

        Assert.Equal("Token inválido. ID do usuário não encontrado.",
            Assert.IsType<UnauthorizedObjectResult>(result).Value);
        harness.UnitOfWork.Verify(item => item.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AdministratorsCannotSubmitLoanRequests()
    {
        var harness = CreateHarness(Principal("21", NivelUsuario.Administrador));

        var result = await harness.Controller.Adicionar(ValidRequest());

        Assert.Equal("Administradores não podem criar empréstimos.",
            Assert.IsType<UnauthorizedObjectResult>(result).Value);
        harness.UnitOfWork.Verify(item => item.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("null-list")]
    [InlineData("empty-list")]
    [InlineData("too-many")]
    [InlineData("null-item")]
    [InlineData("invalid-id")]
    [InlineData("duplicate-id")]
    public async Task CreationRejectsMalformedProductListsBeforeOpeningATransaction(string scenario)
    {
        var request = ValidRequest();
        request.Produtos = scenario switch
        {
            "null-list" => null!,
            "empty-list" => [],
            "too-many" => Enumerable.Range(1, OperationAdmissionPolicy.MaximumLoanItems + 1)
                .Select(id => Item(id)).ToList(),
            "null-item" => [null!],
            "invalid-id" => [Item(0)],
            _ => [Item(4), Item(4)]
        };
        var harness = CreateHarness(Principal("21", NivelUsuario.Mentorado));

        var result = await harness.Controller.Adicionar(request);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var problem = Assert.IsType<ValidationProblemDetails>(badRequest.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
        Assert.NotEmpty(problem.Errors);
        harness.UnitOfWork.Verify(item => item.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        harness.UnitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task CreationRejectsReturnPeriodsOtherThanFiveDaysBeforeOpeningATransaction()
    {
        var request = ValidRequest();
        request.DiasParaDevolucao = LoanDomainRules.ReturnPeriodDays - 1;
        var harness = CreateHarness(Principal("21", NivelUsuario.Mentorado));

        var result = await harness.Controller.Adicionar(request);

        var problem = Assert.IsType<ValidationProblemDetails>(Assert.IsType<BadRequestObjectResult>(result).Value);
        Assert.Equal("loan_return_period_invalid", problem.Extensions["code"]);
        Assert.Contains("diasParaDevolucao", problem.Errors.Keys);
        harness.UnitOfWork.Verify(item => item.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreationRollsBackWhenAnyRequestedProductDoesNotExist()
    {
        var harness = CreateHarness(Principal("21", NivelUsuario.Mentorado));
        harness.ProductRepository
            .Setup(item => item.ObterTodosAsync(
                It.IsAny<Expression<Func<Produto, bool>>>(),
                It.IsAny<Func<IQueryable<Produto>, IQueryable<Produto>>?>()))
            .ReturnsAsync(Array.Empty<Produto>());

        var result = await harness.Controller.Adicionar(ValidRequest(Item(44)));

        AssertProductValidationError(result, "produtos[0].produtoId");
        VerifyAvailabilityTransactionRolledBack(harness);
    }

    [Fact]
    public async Task CreationConflictsWhenRequestedProductIsDeactivated()
    {
        var harness = CreateHarness(Principal("21", NivelUsuario.Mentorado));
        harness.ProductRepository
            .Setup(item => item.ObterTodosAsync(
                It.IsAny<Expression<Func<Produto, bool>>>(),
                It.IsAny<Func<IQueryable<Produto>, IQueryable<Produto>>?>()))
            .ReturnsAsync([Product(44, 5, deactivated: true)]);

        var result = await harness.Controller.Adicionar(ValidRequest(Item(44)));

        var conflict = Assert.IsType<ConflictObjectResult>(result);
        var details = Assert.IsType<ProblemDetails>(conflict.Value);
        Assert.Equal(StatusCodes.Status409Conflict, details.Status);
        Assert.Equal("loan_product_deactivated", details.Extensions["code"]);
        VerifyAvailabilityTransactionRolledBack(harness);
    }

    [Fact]
    public async Task CreationReturnsDomainValidationWhenRequestedQuantityExceedsStock()
    {
        var harness = CreateHarness(Principal("21", NivelUsuario.Mentorado));
        harness.ProductRepository
            .Setup(item => item.ObterTodosAsync(
                It.IsAny<Expression<Func<Produto, bool>>>(),
                It.IsAny<Func<IQueryable<Produto>, IQueryable<Produto>>?>()))
            .ReturnsAsync([Product(44, 1)]);

        var result = await harness.Controller.Adicionar(ValidRequest(Item(44, quantity: 2)));

        var problem = Assert.IsType<ValidationProblemDetails>(Assert.IsType<BadRequestObjectResult>(result).Value);
        Assert.Equal("loan_insufficient_stock", problem.Extensions["code"]);
        Assert.Contains("produtos[0].quantidade", problem.Errors.Keys);
        VerifyAvailabilityTransactionRolledBack(harness);
    }

    private static ControllerHarness CreateHarness(ClaimsPrincipal? user)
    {
        var transaction = new Mock<IDbContextTransaction>();
        transaction.Setup(item => item.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        transaction.Setup(item => item.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var productRepository = new Mock<IRepository<Produto>>();
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.SetupGet(item => item.ProdutoRepository).Returns(productRepository.Object);
        unitOfWork.Setup(item => item.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction.Object);
        unitOfWork.Setup(item => item.LockProductsForMutationAsync(
                It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        unitOfWork.Setup(item => item.CommitAsync()).Returns(Task.CompletedTask);

        var controller = new EmprestimosController(
            unitOfWork.Object,
            Mock.Of<IMapper>(),
            Mock.Of<INotificacaoService>(),
            TimeProvider.System)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = user!,
                    RequestServices = new ServiceCollection()
                        .AddMvcCore()
                        .AddDataAnnotations()
                        .Services
                        .BuildServiceProvider()
                }
            }
        };

        return new ControllerHarness(controller, unitOfWork, transaction, productRepository);
    }

    private static ClaimsPrincipal Principal(string? userId = null, NivelUsuario? role = null)
    {
        var claims = new List<Claim>();
        if (userId is not null)
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));
        if (role is not null)
            claims.Add(new Claim(ClaimTypes.Role, role.Value.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "synthetic"));
    }

    private static AddEmprestimoDTO ValidRequest(params ProdutoQuantidadeDTO[] products) => new()
    {
        DiasParaDevolucao = LoanDomainRules.ReturnPeriodDays,
        Produtos = products.Length == 0 ? [Item(44)] : products.ToList()
    };

    private static ProdutoQuantidadeDTO Item(int productId, int quantity = 1) => new()
    {
        ProdutoId = productId,
        Quantidade = quantity
    };

    private static Produto Product(int id, float quantity, bool deactivated = false) => new()
    {
        Id = id,
        NomeProduto = $"Produto sintético {id}",
        Quantidade = quantity,
        QuantidadeMinima = 1,
        Status = StatusProduto.Disponivel,
        Desativado = deactivated
    };

    private static void AssertProductValidationError(IActionResult result, string field)
    {
        var problem = Assert.IsType<ValidationProblemDetails>(Assert.IsType<BadRequestObjectResult>(result).Value);
        Assert.Contains(field, problem.Errors.Keys);
    }

    private static void VerifyAvailabilityTransactionRolledBack(ControllerHarness harness)
    {
        harness.UnitOfWork.Verify(item => item.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        harness.UnitOfWork.Verify(item => item.LockProductsForMutationAsync(
            It.Is<IEnumerable<int>>(ids => ids.SequenceEqual(ExpectedLockedProductIds)),
            It.IsAny<CancellationToken>()), Times.Once);
        harness.UnitOfWork.Verify(item => item.CommitAsync(), Times.Never);
        harness.Transaction.Verify(item => item.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private sealed record ControllerHarness(
        EmprestimosController Controller,
        Mock<IUnitOfWork> UnitOfWork,
        Mock<IDbContextTransaction> Transaction,
        Mock<IRepository<Produto>> ProductRepository);
}
