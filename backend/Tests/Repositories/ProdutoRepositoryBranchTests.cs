using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Tests.Repositories;

/// <summary>Ramos de cadastro por tipo e de ausência do repositório de produtos.</summary>
public sealed class ProdutoRepositoryBranchTests
{
    [Theory]
    [InlineData(null, "Não indicado")]
    [InlineData("Armário 3", "Armário 3")]
    public async Task AddAsyncGlasswareCurrentlyOverwritesValidadeWithFabricacaoSuspectedDefect(
        string? location,
        string expectedLocation)
    {
        await using var context = CreateContext();
        var repository = CreateRepository(context);
        var expiry = new DateTime(2027, 1, 2, 0, 0, 0, DateTimeKind.Utc);

        await repository.AddAsync(new Vidraria
        {
            NomeProduto = "Béquer sintético",
            Tipo = TipoProduto.Vidraria,
            Quantidade = 4,
            QuantidadeMinima = 1,
            Status = StatusProduto.EmUso,
            UnidadeMedida = UnidadeMedida.Litro,
            LocalizacaoProduto = location,
            DataValidade = expiry,
            Material = MaterialVidraria.VidroBorossilicato,
            Formato = FormatoVidraria.Cilindrica,
            Altura = AlturaVidraria.Intermediaria,
            Capacidade = 250,
            Graduada = true
        });

        var stored = Assert.IsType<Vidraria>(await context.Produtos.SingleAsync());
        Assert.Equal(expectedLocation, stored.LocalizacaoProduto);
        Assert.Equal(StatusProduto.Disponivel, stored.Status);
        Assert.Equal(UnidadeMedida.Unidade, stored.UnidadeMedida);
        // Defeito suspeito (não corrigido, produção fora da posse da T004): ProdutoRepository.cs:194 atribui
        // DataFabricacao = produto.DataValidade para Vidraria, e a DataValidade informada se perde.
        // AddAsync não tem chamador em produção (código morto); o teste só caracteriza o comportamento atual.
        Assert.Equal(expiry, stored.DataFabricacao);
        Assert.Equal(250, stored.Capacidade);
        Assert.True(stored.Graduada);
    }

    [Fact]
    public async Task AddAsyncCopiesChemicalOptionalFields()
    {
        await using var context = CreateContext();
        var repository = CreateRepository(context);

        await repository.AddAsync(new Quimico
        {
            NomeProduto = "Reagente sintético",
            Tipo = TipoProduto.Quimico,
            Quantidade = 3,
            QuantidadeMinima = 1,
            Status = StatusProduto.EmUso,
            UnidadeMedida = UnidadeMedida.Grama,
            EstadoFisico = EstadoFisico.Solido,
            Cor = Cor.Branco,
            Odor = Odor.Inodoro,
            Grupo = Grupo.Sal,
            Densidade = 2.1f,
            PesoMolecular = 58.44f,
            GrauPureza = "PA",
            FormulaQuimica = "NaCl"
        });

        var stored = Assert.IsType<Quimico>(await context.Produtos.SingleAsync());
        Assert.Equal(StatusProduto.Disponivel, stored.Status);
        Assert.Equal("NaCl", stored.FormulaQuimica);
        Assert.Equal("PA", stored.GrauPureza);
        Assert.Equal(58.44f, stored.PesoMolecular);
        Assert.Equal(2.1f, stored.Densidade);
    }

    [Fact]
    public async Task AddAsyncRejectsUnknownProductTypeWithoutSaving()
    {
        await using var context = CreateContext();
        var repository = CreateRepository(context);

        await Assert.ThrowsAsync<ArgumentException>(() => repository.AddAsync(new Produto
        {
            NomeProduto = "Tipo desconhecido",
            Tipo = (TipoProduto)99,
            Quantidade = 1,
            QuantidadeMinima = 1,
            Status = StatusProduto.Disponivel
        }));

        Assert.Empty(await context.Produtos.ToListAsync());
    }

    [Fact]
    public async Task MissingProductIsReportedAsNullAndDeletingItChangesNothing()
    {
        await using var context = CreateContext();
        var repository = CreateRepository(context);
        await repository.AddAsync(new Produto
        {
            NomeProduto = "Produto existente",
            Tipo = TipoProduto.Outro,
            Quantidade = 1,
            QuantidadeMinima = 1,
            Status = StatusProduto.Disponivel
        });

        Assert.Null(await repository.GetByIdAsync(9_999));
        await repository.DeleteAsync(9_999);

        Assert.Single(await context.Produtos.ToListAsync());
    }

    private static AppDbContext CreateContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase($"produto-repository-{Guid.NewGuid():N}")
        .Options);

    private static ProdutoRepository CreateRepository(AppDbContext context) =>
        new(context, NullLogger<ProdutoRepository>.Instance, new UnitOfWork(context));
}
