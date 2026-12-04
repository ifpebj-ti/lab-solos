using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LabSolos_Server_DotNet8.DTOs.Produtos;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tests.Infrastructure;

namespace Tests.Integration;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class MaterialSpreadsheetImportTests(PostgreSqlContainerFixture database)
{
    private const string ImportPath = "/api/Produtos/importacao/";
    private const string ProductPrefix = "Item da planilha ";
    private static readonly string[] CamposVidrariaInvalidos = ["capacidade", "material", "quantidade"];

    [Theory]
    [InlineData(TipoProduto.Quimico)]
    [InlineData(TipoProduto.Vidraria)]
    [InlineData(TipoProduto.Outro)]
    public async Task CadastraTodasAsLinhasNaCategoriaDoModelo(TipoProduto tipo)
    {
        var (factory, scenario) = await PrepararAsync();
        await using var ownedFactory = factory;
        using var client = await AutenticarAsync(factory, scenario.AdministratorEmail, scenario.AdministratorPassword);
        var primeiro = CriarProduto(tipo, "primeiro");
        var segundo = CriarProduto(tipo, "segundo");

        using var response = await client.PostAsJsonAsync(
            ImportPath + tipo, Lote((2, primeiro), (8, segundo)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, payload.GetProperty("cadastrados").GetInt32());
        var gravados = await ObterGravadosAsync(factory);
        Assert.Equal(2, gravados.Length);
        Assert.All(gravados, produto => Assert.Equal(tipo, produto.Tipo));
        Assert.All(gravados, produto => Assert.Equal(7, produto.Quantidade));
        Assert.Contains(gravados, produto => produto.NomeProduto == primeiro.NomeProduto);
        Assert.Contains(gravados, produto => produto.NomeProduto == segundo.NomeProduto);
        switch (tipo)
        {
            case TipoProduto.Quimico:
                Assert.All(gravados, produto =>
                {
                    var quimico = Assert.IsType<Quimico>(produto);
                    Assert.Equal("H₂O", quimico.FormulaQuimica);
                    Assert.Equal(18.015f, quimico.PesoMolecular);
                    Assert.Equal(Grupo.Outros, quimico.Grupo);
                    Assert.Equal(UnidadeMedida.Grama, quimico.UnidadeMedida);
                });
                break;
            case TipoProduto.Vidraria:
                Assert.All(gravados, produto =>
                {
                    var vidraria = Assert.IsType<Vidraria>(produto);
                    Assert.Equal(50.5f, vidraria.Capacidade);
                    Assert.Equal(FormatoVidraria.Pipeta, vidraria.Formato);
                    Assert.Equal(MaterialVidraria.VidroBorossilicato, vidraria.Material);
                    Assert.True(vidraria.Graduada);
                });
                break;
            case TipoProduto.Outro:
                Assert.All(gravados, produto => Assert.Equal(
                    new DateTime(2026, 11, 18, 0, 0, 0, DateTimeKind.Utc), produto.DataValidade));
                break;
        }
    }

    [Fact]
    public async Task LinhaInvalidaDepoisDeValidaRejeitaLoteEApontaCampos()
    {
        var (factory, scenario) = await PrepararAsync();
        await using var ownedFactory = factory;
        using var client = await AutenticarAsync(factory, scenario.AdministratorEmail, scenario.AdministratorPassword);
        var invalido = CriarProduto(TipoProduto.Vidraria, "inválido");
        invalido.Capacidade = -1;
        invalido.Quantidade = 1.5f;
        invalido.Material = "Material desconhecido";

        using var response = await client.PostAsJsonAsync(
            ImportPath + TipoProduto.Vidraria,
            Lote((2, CriarProduto(TipoProduto.Vidraria, "válido")), (14, invalido)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var erros = payload.GetProperty("erros").EnumerateArray().ToArray();
        Assert.Equal(
            CamposVidrariaInvalidos,
            erros.Select(erro => erro.GetProperty("campo").GetString()).Order().ToArray());
        Assert.All(erros, erro =>
        {
            Assert.Equal(14, erro.GetProperty("linha").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(erro.GetProperty("mensagem").GetString()));
        });
        Assert.Empty(await ObterGravadosAsync(factory));
    }

    [Fact]
    public async Task CategoriaDivergenteRejeitaLote()
    {
        var (factory, scenario) = await PrepararAsync();
        await using var ownedFactory = factory;
        using var client = await AutenticarAsync(factory, scenario.AdministratorEmail, scenario.AdministratorPassword);

        using var response = await client.PostAsJsonAsync(
            ImportPath + TipoProduto.Vidraria, Lote((6, CriarProduto(TipoProduto.Outro, "divergente"))));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var erro = Assert.Single(payload.GetProperty("erros").EnumerateArray());
        Assert.Equal(6, erro.GetProperty("linha").GetInt32());
        Assert.Equal("tipo", erro.GetProperty("campo").GetString());
        Assert.Empty(await ObterGravadosAsync(factory));
    }

    [Fact]
    public async Task ErroDeDadosTemPrioridadeSobreConfirmacaoDeVencido()
    {
        var (factory, scenario) = await PrepararAsync();
        await using var ownedFactory = factory;
        using var client = await AutenticarAsync(factory, scenario.AdministratorEmail, scenario.AdministratorPassword);
        var vencido = CriarProduto(TipoProduto.Quimico, "vencido");
        vencido.DataValidade = "2026-11-16";
        var invalido = CriarProduto(TipoProduto.Quimico, "inválido");
        invalido.PesoMolecular = 0.0001m;

        using var response = await client.PostAsJsonAsync(
            ImportPath + TipoProduto.Quimico, Lote((2, vencido), (4, invalido)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var erro = Assert.Single(payload.GetProperty("erros").EnumerateArray());
        Assert.Equal(4, erro.GetProperty("linha").GetInt32());
        Assert.Equal("pesoMolecular", erro.GetProperty("campo").GetString());
        Assert.Empty(await ObterGravadosAsync(factory));
    }

    [Fact]
    public async Task VencidosExigemConfirmacaoPorLinhaAntesDeGravar()
    {
        var (factory, scenario) = await PrepararAsync();
        await using var ownedFactory = factory;
        using var client = await AutenticarAsync(factory, scenario.AdministratorEmail, scenario.AdministratorPassword);
        var valido = CriarProduto(TipoProduto.Quimico, "válido");
        var vencido = CriarProduto(TipoProduto.Quimico, "vencido");
        vencido.DataValidade = "2026-11-16";
        var lote = Lote((2, valido), (9, vencido));

        using (var response = await client.PostAsJsonAsync(ImportPath + TipoProduto.Quimico, lote))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
            var confirmacao = Assert.Single(payload.GetProperty("confirmacoes").EnumerateArray());
            Assert.Equal(9, confirmacao.GetProperty("linha").GetInt32());
            Assert.Equal(vencido.DataValidade, confirmacao.GetProperty("dataValidade").GetString());
            Assert.Empty(await ObterGravadosAsync(factory));
        }

        vencido.DataValidadeConfirmada = vencido.DataValidade;
        using var validResponse = await client.PostAsJsonAsync(ImportPath + TipoProduto.Quimico, lote);
        Assert.Equal(HttpStatusCode.Created, validResponse.StatusCode);
        Assert.Equal(2, (await ObterGravadosAsync(factory)).Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    public async Task RecusaLoteForaDoLimite(int quantidade)
    {
        var (factory, scenario) = await PrepararAsync();
        await using var ownedFactory = factory;
        using var client = await AutenticarAsync(factory, scenario.AdministratorEmail, scenario.AdministratorPassword);
        var produto = CriarProduto(TipoProduto.Outro, "limite");
        var linhas = Enumerable.Range(2, quantidade).Select(linha => (linha, produto)).ToArray();

        using var response = await client.PostAsJsonAsync(ImportPath + TipoProduto.Outro, Lote(linhas));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Empty(await ObterGravadosAsync(factory));
    }

    [Fact]
    public async Task ImportacaoExigePermissaoAdministrativa()
    {
        var (factory, scenario) = await PrepararAsync();
        await using var ownedFactory = factory;
        using var anonimo = factory.CreateClient();
        using var naoAdmin = await AutenticarAsync(factory, scenario.BorrowerEmail, scenario.BorrowerPassword);
        var lote = Lote((2, CriarProduto(TipoProduto.Outro, "restrito")));

        using var semSessao = await anonimo.PostAsJsonAsync(ImportPath + TipoProduto.Outro, lote);
        using var semPermissao = await naoAdmin.PostAsJsonAsync(ImportPath + TipoProduto.Outro, lote);

        Assert.Equal(HttpStatusCode.Unauthorized, semSessao.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, semPermissao.StatusCode);
        Assert.Empty(await ObterGravadosAsync(factory));
    }

    [Fact]
    public async Task VidrariaAceitaOmissaoDeQuantidadesEOpcoes()
    {
        var (factory, scenario) = await PrepararAsync();
        await using var ownedFactory = factory;
        using var client = await AutenticarAsync(factory, scenario.AdministratorEmail, scenario.AdministratorPassword);
        var lote = new
        {
            linhas = new[]
            {
                new
                {
                    linha = 2,
                    produto = new
                    {
                        tipo = "Vidraria",
                        nomeProduto = ProductPrefix + "com campos opcionais vazios",
                        capacidade = 80
                    }
                }
            }
        };

        using var response = await client.PostAsJsonAsync(ImportPath + TipoProduto.Vidraria, lote);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var vidraria = Assert.IsType<Vidraria>(Assert.Single(await ObterGravadosAsync(factory)));
        Assert.Equal(0, vidraria.Quantidade);
        Assert.Equal(0, vidraria.QuantidadeMinima);
        Assert.Equal(FormatoVidraria.Indefinido, vidraria.Formato);
        Assert.Equal(MaterialVidraria.Indefinido, vidraria.Material);
    }

    [Fact]
    public async Task ValidadePassadaDeOutroMaterialRetornaErroDeCampo()
    {
        var (factory, scenario) = await PrepararAsync();
        await using var ownedFactory = factory;
        using var client = await AutenticarAsync(factory, scenario.AdministratorEmail, scenario.AdministratorPassword);
        var vencido = CriarProduto(TipoProduto.Outro, "vencido");
        vencido.DataValidade = "2026-11-16";

        using var response = await client.PostAsJsonAsync(
            ImportPath + TipoProduto.Outro, Lote((12, vencido)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var erro = Assert.Single(payload.GetProperty("erros").EnumerateArray());
        Assert.Equal(12, erro.GetProperty("linha").GetInt32());
        Assert.Equal("dataValidade", erro.GetProperty("campo").GetString());
        Assert.Empty(await ObterGravadosAsync(factory));
    }

    private static object Lote(params (int Linha, AddProdutoDTO Produto)[] entradas) => new
    {
        linhas = entradas.Select(entrada => new { linha = entrada.Linha, produto = entrada.Produto }).ToArray()
    };

    private static AddProdutoDTO CriarProduto(TipoProduto tipo, string nome)
    {
        var produto = new AddProdutoDTO
        {
            Tipo = tipo.ToString(),
            NomeProduto = ProductPrefix + nome,
            Quantidade = 7,
            QuantidadeMinima = 2
        };

        if (tipo == TipoProduto.Quimico)
        {
            produto.FormulaQuimica = "H₂O";
            produto.PesoMolecular = 18.015m;
            produto.Grupo = nameof(Grupo.Outros);
            produto.UnidadeMedida = nameof(UnidadeMedida.Grama);
        }

        if (tipo == TipoProduto.Vidraria)
        {
            produto.Formato = nameof(FormatoVidraria.Pipeta);
            produto.Material = nameof(MaterialVidraria.VidroBorossilicato);
            produto.Capacidade = 50.5f;
            produto.Graduada = true;
        }
        else
        {
            produto.DataFabricacao = "2026-11-01";
            produto.DataValidade = "2026-11-18";
        }

        return produto;
    }

    private async Task<(IntegrationWebApplicationFactory Factory, CriticalScenarioData Scenario)> PrepararAsync()
    {
        var scenario = CriticalScenarioData.Create("material-spreadsheet");
        var clock = new ControlledTimeProvider(new DateTimeOffset(2026, 11, 17, 15, 0, 0, TimeSpan.Zero));
        var factory = new IntegrationWebApplicationFactory(database, new() { TimeProvider = clock });
        await factory.RecreateDatabaseAsync();

        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Usuario>>();
        await scenario.PersistAsync(context, hasher, clock);
        return (factory, scenario);
    }

    private static async Task<HttpClient> AutenticarAsync(
        IntegrationWebApplicationFactory factory, string email, string password)
    {
        var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/Auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", payload.GetProperty("token").GetString());
        return client;
    }

    private static async Task<Produto[]> ObterGravadosAsync(IntegrationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await context.Produtos.AsNoTracking()
            .Where(produto => produto.NomeProduto.StartsWith(ProductPrefix))
            .ToArrayAsync();
    }
}
