using AutoMapper;
using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.DTOs.Produtos;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Newtonsoft.Json.Linq;

namespace Tests.Controllers;

public sealed class ProdutosControllerCatmatBranchTests
{
    [Fact]
    public async Task AtualizacaoLegadaAceitaCatmatNuloQuandoOProdutoNaoTemCatmat()
    {
        var harness = Harness.Create(catmat: null);

        var result = await harness.Controller.Atualizar(17, JObject.Parse("{\"id\":17,\"catmat\":null}"));

        Assert.IsType<NoContentResult>(result);
        harness.Transaction.Verify(item => item.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        harness.UnitOfWork.Verify(item => item.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task AtualizacaoLegadaRecusaCatmatInformadoQuandoOProdutoNaoTemCatmat()
    {
        var harness = Harness.Create(catmat: null);

        var result = await harness.Controller.Atualizar(17, JObject.Parse("{\"catmat\":\"MAT-1\"}"));

        var problem = Assert.IsType<ValidationProblemDetails>(Assert.IsType<BadRequestObjectResult>(result).Value);
        Assert.Equal("product_patch_field_forbidden", problem.Extensions["code"]);
        Assert.Contains("catmat", problem.Errors.Keys);
        harness.Transaction.Verify(item => item.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private sealed class Harness
    {
        private Harness(string? catmat)
        {
            var product = new Produto
            {
                Id = 17,
                NomeProduto = "Produto sintético",
                Quantidade = 3,
                QuantidadeMinima = 1,
                Status = StatusProduto.Disponivel,
                Catmat = catmat
            };
            Transaction.Setup(item => item.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            UnitOfWork.Setup(item => item.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Transaction.Object);
            var products = new Mock<IProdutoRepository>();
            products.Setup(item => item.LockForLoanDecisionAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            products.Setup(item => item.GetByIdAsync(17)).ReturnsAsync(product);
            var mapper = new Mock<IMapper>();
            mapper.Setup(item => item.Map<ProdutoDTOPatchRequest>(product)).Returns(new ProdutoDTOPatchRequest());
            mapper.Setup(item => item.Map<ProdutoDTOPatchResponse>(product)).Returns(new ProdutoDTOPatchResponse
            {
                Id = 17,
                NomeProduto = product.NomeProduto,
                Status = product.Status.ToString(),
                DataFabricacao = string.Empty,
                DataValidade = string.Empty
            });

            Controller = new ProdutosController(
                Mock.Of<IProdutoService>(),
                Mock.Of<IUtilitiesService>(),
                NullLogger<ProdutosController>.Instance,
                UnitOfWork.Object,
                mapper.Object,
                products.Object)
            {
                ControllerContext = ControllerTestSupport.ContextWithProblemDetails()
            };
        }

        public ProdutosController Controller { get; }

        public Mock<IUnitOfWork> UnitOfWork { get; } = new();

        public Mock<IDbContextTransaction> Transaction { get; } = new();

        public static Harness Create(string? catmat) => new(catmat);
    }
}
