using System.Globalization;
using AutoMapper;
using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.DTOs;
using LabSolos_Server_DotNet8.DTOs.Lotes;
using LabSolos_Server_DotNet8.DTOs.Produtos;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Tests.Controllers;

public sealed class LoteControllerBranchTests
{
    private static readonly int[] MissingProductIds = [41];

    [Fact]
    public async Task InvalidLoteIsRejectedBeforeOpeningTransaction()
    {
        await using var context = CreateContext();
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var controller = CreateController(context, unitOfWork.Object, Mock.Of<IMapper>());
        var invalid = ValidLote();
        invalid.CodigoLote = " ";

        var result = await controller.AdicionarLote(invalid);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var problem = Assert.IsType<ValidationProblemDetails>(badRequest.Value);
        Assert.Contains("codigoLote", problem.Errors.Keys);
        Assert.Equal("validation_failed", problem.Extensions["code"]);
        unitOfWork.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MissingInventoryProductIsRejectedByTheController()
    {
        await using var context = CreateContext();
        var unitOfWork = CreateUnitOfWork(out _);
        var controller = CreateController(context, unitOfWork.Object, Mock.Of<IMapper>());

        var result = await controller.AdicionarLote(ValidLote(41));

        AssertProductValidationError(result);
        unitOfWork.Verify(item => item.LockProductsForMutationAsync(
            It.Is<IEnumerable<int>>(ids => ids.SequenceEqual(MissingProductIds)),
            It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task InactiveInventoryProductIsRejected()
    {
        await using var context = CreateContext();
        context.Produtos.Add(Product(42, deactivated: true));
        await context.SaveChangesAsync();
        var unitOfWork = CreateUnitOfWork(out _);

        var result = await CreateController(context, unitOfWork.Object, Mock.Of<IMapper>())
            .AdicionarLote(ValidLote(42));

        AssertProductValidationError(result);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task ProductWithDifferentTypeIsRejected()
    {
        await using var context = CreateContext();
        context.Produtos.Add(Product(43));
        await context.SaveChangesAsync();
        var unitOfWork = CreateUnitOfWork(out _);
        var requestedChemicalLote = ValidLote(43);
        requestedChemicalLote.Tipo = nameof(TipoProduto.Quimico);
        requestedChemicalLote.DataValidade = "2027-01-01";
        requestedChemicalLote.FormulaQuimica = "H2O";
        requestedChemicalLote.UnidadeMedida = nameof(UnidadeMedida.Grama);
        requestedChemicalLote.EstadoFisico = nameof(EstadoFisico.Solido);
        requestedChemicalLote.Cor = nameof(Cor.Incolor);
        requestedChemicalLote.Odor = nameof(Odor.Inodoro);
        requestedChemicalLote.Grupo = nameof(Grupo.Outros);

        var result = await CreateController(context, unitOfWork.Object, Mock.Of<IMapper>())
            .AdicionarLote(requestedChemicalLote);

        AssertProductValidationError(result);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task ProductAlreadyLinkedToAnotherLoteReturnsConflict()
    {
        await using var context = CreateContext();
        var existingLote = new Lote { Id = 99, CodigoLote = "LOTE-EXISTENTE" };
        context.Lotes.Add(existingLote);
        context.Produtos.Add(Product(44, lotId: existingLote.Id));
        await context.SaveChangesAsync();
        var unitOfWork = CreateUnitOfWork(out _);

        var result = await CreateController(context, unitOfWork.Object, Mock.Of<IMapper>())
            .AdicionarLote(ValidLote(44));

        var conflict = Assert.IsType<ConflictObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(conflict.Value);
        Assert.Equal(StatusCodes.Status409Conflict, problem.Status);
        Assert.Equal("operation_conflict", problem.Extensions["code"]);
        var errors = Assert.IsType<Dictionary<string, string[]>>(problem.Extensions["errors"]);
        Assert.Contains("produtoIds", errors.Keys);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task ValidLoteCreatesRecordAndProjectsItsProductWithoutNestedLote()
    {
        await using var context = CreateContext();
        var product = Product(45);
        context.Produtos.Add(product);
        await context.SaveChangesAsync();
        var unitOfWork = CreateUnitOfWork(out var transaction);
        var mapper = CreateMapper();
        var controller = CreateController(context, unitOfWork.Object, mapper.Object);
        var dto = ValidLote(45);
        var mappedLote = new Lote { CodigoLote = dto.CodigoLote! };
        mapper.Setup(item => item.Map<Lote>(dto)).Returns(mappedLote);
        mapper.Setup(item => item.Map<LoteDTO>(mappedLote))
            .Returns(new LoteDTO { CodigoLote = mappedLote.CodigoLote });
        mapper.Setup(item => item.Map<ProdutoDTO>(product))
            .Returns(new ProdutoDTO
            {
                Id = product.Id,
                NomeProduto = product.NomeProduto,
                Catmat = "",
                TipoProduto = nameof(TipoProduto.Outro),
                UltimaModificacao = "2026-11-30",
                Lote = new LoteDTO { CodigoLote = "should-be-cleared" }
            });

        var result = await controller.AdicionarLote(dto);

        var created = Assert.IsType<CreatedAtActionResult>(result);
        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        var response = Assert.IsType<LoteDTO>(created.Value);
        Assert.Equal("LOTE-SINTETICO", response.CodigoLote);
        var projectedProduct = Assert.Single(response.Produtos);
        Assert.Equal(product.Id, projectedProduct.Id);
        Assert.Null(projectedProduct.Lote);
        Assert.Same(product, Assert.Single(mappedLote.Produtos!));
        Assert.Equal(EntityState.Added, context.Entry(mappedLote).State);
        unitOfWork.Verify(item => item.CommitAsync(), Times.Once);
        transaction.Verify(item => item.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(404)]
    [InlineData(405)]
    public async Task LoteQueriesReturnNotFoundForUnknownIdentifiers(int id)
    {
        await using var context = CreateContext();
        var controller = CreateController(context, Mock.Of<IUnitOfWork>(), Mock.Of<IMapper>());

        var result = id == 404
            ? await controller.ObterLotePeloId(id)
            : await controller.ObterLotePeloCodigo(id.ToString(CultureInfo.InvariantCulture));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task LoteQueriesProjectExistingRows()
    {
        await using var context = CreateContext();
        var lote = new Lote { Id = 46, CodigoLote = "LOTE-CONSULTA" };
        context.Lotes.Add(lote);
        context.Entry(lote).Property<string>("CodigoNormalizado").CurrentValue = "lote-consulta";
        await context.SaveChangesAsync();
        var mapper = new Mock<IMapper>(MockBehavior.Strict);
        mapper.Setup(item => item.Map<LoteDTO>(It.Is<Lote>(source => source.Id == 46)))
            .Returns((Lote source) => new LoteDTO { CodigoLote = source.CodigoLote });
        var controller = CreateController(context, Mock.Of<IUnitOfWork>(), mapper.Object);

        var byId = await controller.ObterLotePeloId(46);
        var byCode = await controller.ObterLotePeloCodigo(" LOTE-CONSULTA ");

        Assert.Equal("LOTE-CONSULTA", Assert.IsType<LoteDTO>(Assert.IsType<OkObjectResult>(byId).Value).CodigoLote);
        Assert.Equal("LOTE-CONSULTA", Assert.IsType<LoteDTO>(Assert.IsType<OkObjectResult>(byCode).Value).CodigoLote);
        mapper.Verify(item => item.Map<LoteDTO>(It.IsAny<Lote>()), Times.Exactly(2));
        mapper.VerifyNoOtherCalls();
    }

    private static LoteController CreateController(AppDbContext context, IUnitOfWork unitOfWork, IMapper mapper) =>
        new(new LoteService(NullLogger<LoteService>.Instance), unitOfWork, mapper, context)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

    private static Mock<IMapper> CreateMapper()
    {
        return new Mock<IMapper>(MockBehavior.Loose);
    }

    private static Mock<IUnitOfWork> CreateUnitOfWork(out Mock<IDbContextTransaction> transaction)
    {
        transaction = new Mock<IDbContextTransaction>();
        transaction.Setup(item => item.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        transaction.Setup(item => item.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        unitOfWork.Setup(item => item.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction.Object);
        unitOfWork.Setup(item => item.LockProductsForMutationAsync(
                It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        unitOfWork.Setup(item => item.CommitAsync()).Returns(Task.CompletedTask);
        return unitOfWork;
    }

    private static AppDbContext CreateContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"LoteControllerBranchTests-{Guid.NewGuid():N}")
            .Options);

    private static AddLoteDTO ValidLote(int productId = 1) => new()
    {
        CodigoLote = "LOTE-SINTETICO",
        ProdutoIds = [productId],
        QuantidadeLote = 1,
        NomeProduto = "Produto sintético",
        Tipo = nameof(TipoProduto.Outro),
        Quantidade = 4,
        QuantidadeMinima = 1,
        LocalizacaoProduto = "Prateleira sintética"
    };

    private static Produto Product(int id, bool deactivated = false, int? lotId = null) => new()
    {
        Id = id,
        NomeProduto = $"Produto sintético {id}",
        Quantidade = 4,
        QuantidadeMinima = 1,
        Status = StatusProduto.Disponivel,
        Desativado = deactivated,
        LoteId = lotId
    };

    private static void AssertProductValidationError(IActionResult result)
    {
        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var problem = Assert.IsType<ValidationProblemDetails>(badRequest.Value);
        Assert.Contains("produtoIds", problem.Errors.Keys);
        Assert.Equal("validation_failed", problem.Extensions["code"]);
    }
}
