using AutoMapper;
using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.DTOs;
using LabSolos_Server_DotNet8.DTOs.Produtos;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Tests.Controllers;

public sealed class ProdutosControllerImportacaoBranchTests
{
    [Theory]
    [InlineData("quimico")]
    [InlineData("1")]
    [InlineData("Inexistente")]
    public async Task CategoriaForaDoNomeCanonicoRetornaProblemaSemValidarLinhas(string categoria)
    {
        var harness = ControllerHarness.Create();

        var result = await harness.Controller.Importar(
            categoria,
            Lote((2, Quimico("Ácido sintético"))),
            ControllerTestSupport.CivilDay());

        var problem = ControllerTestSupport.AssertProblem(result, StatusCodes.Status400BadRequest);
        Assert.Equal("Categoria de importação inválida.", problem.Title);
        harness.VerifyNothingPersisted();
    }

    [Fact]
    public async Task LoteSemLinhasRetornaProblemaDeLimite()
    {
        var harness = ControllerHarness.Create();

        var result = await harness.Controller.Importar(
            nameof(TipoProduto.Outro),
            new ImportacaoProdutosDTO(null),
            ControllerTestSupport.CivilDay());

        var problem = ControllerTestSupport.AssertProblem(result, StatusCodes.Status400BadRequest);
        Assert.Contains("500", problem.Title);
        harness.VerifyNothingPersisted();
    }

    public static TheoryData<string> NumeracoesInvalidas => new()
    {
        "linha-nula",
        "cabecalho",
        "alem-do-excel",
        "repetida"
    };

    [Theory]
    [MemberData(nameof(NumeracoesInvalidas))]
    public async Task NumeracaoDeLinhaInvalidaOuRepetidaRejeitaOLoteInteiro(string cenario)
    {
        var harness = ControllerHarness.Create();
        var produto = Outro("Material sintético");
        IReadOnlyList<LinhaImportacaoProdutoDTO?> linhas = cenario switch
        {
            "linha-nula" => [new LinhaImportacaoProdutoDTO(2, produto), null],
            "cabecalho" => [new LinhaImportacaoProdutoDTO(1, produto)],
            "alem-do-excel" => [new LinhaImportacaoProdutoDTO(1_048_577, produto)],
            _ => [new LinhaImportacaoProdutoDTO(3, produto), new LinhaImportacaoProdutoDTO(3, produto)]
        };

        var result = await harness.Controller.Importar(
            nameof(TipoProduto.Outro),
            new ImportacaoProdutosDTO(linhas),
            ControllerTestSupport.CivilDay());

        var problem = ControllerTestSupport.AssertProblem(result, StatusCodes.Status400BadRequest);
        Assert.Equal("O lote contém numeração de linha inválida ou repetida.", problem.Title);
        harness.VerifyNothingPersisted();
    }

    [Fact]
    public async Task LinhaSemDadosDoMaterialApontaErroNoNome()
    {
        var harness = ControllerHarness.Create();

        var result = await harness.Controller.Importar(
            nameof(TipoProduto.Outro),
            new ImportacaoProdutosDTO([new LinhaImportacaoProdutoDTO(5, null)]),
            ControllerTestSupport.CivilDay());

        var erro = Assert.Single(AssertImportErrors(result));
        Assert.Equal(new ErroImportacaoProdutoDTO(5, "nomeProduto", "Informe os dados do material."), erro);
        harness.VerifyNothingPersisted();
    }

    public static TheoryData<string, string> CamposTextuaisInvalidos => new()
    {
        { "nome-em-branco", "nomeProduto" },
        { "nome-curto", "nomeProduto" },
        { "nome-longo", "nomeProduto" },
        { "nome-com-nulo", "nomeProduto" },
        { "fornecedor-com-nulo", "fornecedor" },
        { "localizacao-com-nulo", "localizacaoProduto" },
        { "quantidade-ausente", "quantidade" },
        { "quantidade-fracionada", "quantidade" },
        { "quantidade-acima-do-limite", "quantidade" },
        { "minima-negativa", "quantidadeMinima" },
        { "fabricacao-invalida", "dataFabricacao" },
        { "validade-invalida", "dataValidade" }
    };

    [Theory]
    [MemberData(nameof(CamposTextuaisInvalidos))]
    public async Task CampoInvalidoDeOutroMaterialApontaLinhaECampo(string cenario, string campo)
    {
        var harness = ControllerHarness.Create();
        var produto = cenario switch
        {
            "nome-em-branco" => Outro("   "),
            "nome-curto" => Outro("ab"),
            "nome-longo" => Outro(new string('m', 101)),
            "nome-com-nulo" => Outro("Material\0oculto"),
            "fornecedor-com-nulo" => Outro("Material sintético", fornecedor: "Forn\0ecedor"),
            "localizacao-com-nulo" => Outro("Material sintético", localizacao: "Armário\0 1"),
            "quantidade-ausente" => Outro("Material sintético", quantidade: null),
            "quantidade-fracionada" => Outro("Material sintético", quantidade: 1.5f),
            "quantidade-acima-do-limite" => Outro("Material sintético", quantidade: 100_001f),
            "minima-negativa" => Outro("Material sintético", quantidadeMinima: -1f),
            "fabricacao-invalida" => Outro("Material sintético", fabricacao: "2026-02-30"),
            _ => Outro("Material sintético", validade: "18/11/2026")
        };

        var result = await harness.Controller.Importar(
            nameof(TipoProduto.Outro),
            Lote((7, produto)),
            ControllerTestSupport.CivilDay());

        var erros = AssertImportErrors(result);
        var erro = Assert.Single(erros, item => item.Campo == campo);
        Assert.Equal(7, erro.Linha);
        Assert.False(string.IsNullOrWhiteSpace(erro.Mensagem));
        harness.VerifyNothingPersisted();
    }

    public static TheoryData<string, string> CamposQuimicosInvalidos => new()
    {
        { "formula-ausente", "formulaQuimica" },
        { "unidade-invalida", "unidadeMedida" },
        { "unidade-ausente", "unidadeMedida" },
        { "formula-com-caractere-invalido", "formulaQuimica" },
        { "confirmacao-mal-formatada", "dataValidadeConfirmada" },
        { "grupo-invalido", "grupo" }
    };

    [Theory]
    [MemberData(nameof(CamposQuimicosInvalidos))]
    public async Task CampoInvalidoDeQuimicoApontaLinhaECampo(string cenario, string campo)
    {
        var harness = ControllerHarness.Create();
        var produto = cenario switch
        {
            "formula-ausente" => Quimico("Ácido sintético", formula: " "),
            "unidade-invalida" => Quimico("Ácido sintético", unidade: "Galao"),
            "unidade-ausente" => Quimico("Ácido sintético", unidade: null),
            "formula-com-caractere-invalido" => Quimico("Ácido sintético", formula: "H2O;DROP"),
            "confirmacao-mal-formatada" => Quimico("Ácido sintético", confirmacao: "17/11/2026"),
            _ => Quimico("Ácido sintético", grupo: "Indefinido")
        };

        var result = await harness.Controller.Importar(
            nameof(TipoProduto.Quimico),
            Lote((3, produto)),
            ControllerTestSupport.CivilDay());

        var erros = AssertImportErrors(result);
        var erro = Assert.Single(erros, item => item.Campo == campo);
        Assert.Equal(3, erro.Linha);
        harness.VerifyNothingPersisted();
    }

    [Fact]
    public async Task QuimicoComUnidadeLegadaEValidadeFuturaEhCadastrado()
    {
        var harness = ControllerHarness.Create();

        var result = await harness.Controller.Importar(
            nameof(TipoProduto.Quimico),
            Lote(
                (2, Quimico("Ácido sintético", unidade: "Metro_cubico")),
                (3, Quimico("Base sintética", unidade: "Centimetro_cubico"))),
            ControllerTestSupport.CivilDay());

        var created = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        Assert.Equal(2, ControllerTestSupport.ReadProperty<int>(created.Value, "cadastrados"));
        Assert.Equal(
            [nameof(UnidadeMedida.MetroCubico), nameof(UnidadeMedida.CentimetroCubico)],
            harness.MappedChemicals.Select(item => item.UnidadeMedida));
        harness.Products.Verify(item => item.Criar(It.IsAny<Produto>()), Times.Exactly(2));
        harness.UnitOfWork.Verify(item => item.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task VidrariaComNomeLongoEOpcoesInvalidasApontaCadaCampo()
    {
        var harness = ControllerHarness.Create();
        var produto = new ProdutoImportadoDTO
        {
            Tipo = nameof(TipoProduto.Vidraria),
            NomeProduto = new string('v', 51),
            Capacidade = 100_001f,
            Formato = "Cubo",
            Material = "Vidro"
        };

        var result = await harness.Controller.Importar(
            nameof(TipoProduto.Vidraria),
            Lote((4, produto)),
            ControllerTestSupport.CivilDay());

        var campos = AssertImportErrors(result).Select(item => item.Campo).Order().ToArray();
        Assert.Equal(["capacidade", "formato", "material", "nomeProduto"], campos);
        harness.VerifyNothingPersisted();
    }

    [Fact]
    public async Task VidrariaSemCapacidadeApontaCampoDeCapacidade()
    {
        var harness = ControllerHarness.Create();
        var produto = new ProdutoImportadoDTO
        {
            Tipo = nameof(TipoProduto.Vidraria),
            NomeProduto = "Béquer sintético"
        };

        var result = await harness.Controller.Importar(
            nameof(TipoProduto.Vidraria),
            Lote((6, produto)),
            ControllerTestSupport.CivilDay());

        var erro = Assert.Single(AssertImportErrors(result), item => item.Campo == "capacidade");
        Assert.Equal(6, erro.Linha);
        harness.VerifyNothingPersisted();
    }

    [Fact]
    public async Task RegraDoServicoSemErroPorCampoViraErroGeralDaLinha()
    {
        var service = new Mock<IProdutoService>(MockBehavior.Strict);
        service.Setup(item => item.ValidarEstruturaProduto(It.IsAny<AddProdutoDTO>()))
            .Returns(new ResultadoValidacaoDTO { Validado = false, Mensagem = "Regra de cadastro violada." });
        var harness = ControllerHarness.Create(service.Object);

        var result = await harness.Controller.Importar(
            nameof(TipoProduto.Outro),
            Lote((9, Outro("Material sintético"))),
            ControllerTestSupport.CivilDay());

        var erro = Assert.Single(AssertImportErrors(result));
        Assert.Equal(new ErroImportacaoProdutoDTO(9, "produto", "Regra de cadastro violada."), erro);
        harness.VerifyNothingPersisted();
    }

    private static List<ErroImportacaoProdutoDTO> AssertImportErrors(ActionResult result)
    {
        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(badRequest.Value);
        Assert.Equal("Corrija os dados indicados antes de importar a planilha.", problem.Title);
        return Assert.IsType<List<ErroImportacaoProdutoDTO>>(problem.Extensions["erros"]);
    }

    private static ImportacaoProdutosDTO Lote(params (int Linha, ProdutoImportadoDTO Produto)[] linhas) =>
        new(linhas.Select<(int Linha, ProdutoImportadoDTO Produto), LinhaImportacaoProdutoDTO?>(item => new LinhaImportacaoProdutoDTO(item.Linha, item.Produto))
            .ToList());

    private static ProdutoImportadoDTO Outro(
        string nome,
        string? fornecedor = null,
        string? localizacao = null,
        float? quantidade = 4,
        float? quantidadeMinima = 1,
        string fabricacao = "2026-11-01",
        string validade = "2027-11-01") => new()
    {
        Tipo = nameof(TipoProduto.Outro),
        NomeProduto = nome,
        Fornecedor = fornecedor,
        LocalizacaoProduto = localizacao,
        Quantidade = quantidade,
        QuantidadeMinima = quantidadeMinima,
        DataFabricacao = fabricacao,
        DataValidade = validade
    };

    private static ProdutoImportadoDTO Quimico(
        string nome,
        string? formula = "H2O",
        string? unidade = nameof(UnidadeMedida.Grama),
        string? confirmacao = null,
        string grupo = nameof(Grupo.Outros)) => new()
    {
        Tipo = nameof(TipoProduto.Quimico),
        NomeProduto = nome,
        Quantidade = 3,
        QuantidadeMinima = 1,
        DataFabricacao = "2026-11-01",
        DataValidade = "2027-11-01",
        DataValidadeConfirmada = confirmacao,
        FormulaQuimica = formula,
        UnidadeMedida = unidade,
        Grupo = grupo
    };

    private sealed class ControllerHarness
    {
        private ControllerHarness(IProdutoService? service)
        {
            UnitOfWork.SetupGet(item => item.ProdutoRepository).Returns(Products.Object);
            UnitOfWork.Setup(item => item.CommitAsync()).Returns(Task.CompletedTask);
            Products.Setup(item => item.Criar(It.IsAny<Produto>())).Returns((Produto produto) => produto);
            // Moq casa argumentos genéricos por atribuição: a configuração mais geral vem primeiro.
            Mapper.Setup(item => item.Map<Produto>(It.IsAny<AddProdutoDTO>()))
                .Returns((object source) => new Produto
                {
                    NomeProduto = ((AddProdutoDTO)source).NomeProduto,
                    Quantidade = ((AddProdutoDTO)source).Quantidade,
                    QuantidadeMinima = ((AddProdutoDTO)source).QuantidadeMinima,
                    Status = StatusProduto.Disponivel
                });
            Mapper.Setup(item => item.Map<Quimico>(It.IsAny<AddProdutoDTO>()))
                .Returns((object source) =>
                {
                    MappedChemicals.Add((AddProdutoDTO)source);
                    return new Quimico
                    {
                        NomeProduto = ((AddProdutoDTO)source).NomeProduto,
                        Quantidade = ((AddProdutoDTO)source).Quantidade,
                        QuantidadeMinima = ((AddProdutoDTO)source).QuantidadeMinima,
                        Status = StatusProduto.Disponivel,
                        Cor = Cor.Indefinido,
                        Odor = Odor.Indefinido,
                        Grupo = Grupo.Outros
                    };
                });

            Controller = new ProdutosController(
                service ?? new ProdutoService(NullLogger<ProdutoService>.Instance, ControllerTestSupport.CivilDay()),
                new UtilitiesService(),
                NullLogger<ProdutosController>.Instance,
                UnitOfWork.Object,
                Mapper.Object,
                Mock.Of<IProdutoRepository>())
            {
                ControllerContext = ControllerTestSupport.ContextWithProblemDetails()
            };
        }

        public ProdutosController Controller { get; }

        public Mock<IUnitOfWork> UnitOfWork { get; } = new();

        public Mock<IRepository<Produto>> Products { get; } = new();

        public Mock<IMapper> Mapper { get; } = new();

        public List<AddProdutoDTO> MappedChemicals { get; } = [];

        public static ControllerHarness Create(IProdutoService? service = null) => new(service);

        public void VerifyNothingPersisted()
        {
            Products.Verify(item => item.Criar(It.IsAny<Produto>()), Times.Never);
            UnitOfWork.Verify(item => item.CommitAsync(), Times.Never);
        }
    }
}
