using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using Microsoft.EntityFrameworkCore;

namespace Tests.Services;

/// <summary>Painel de quantidades do sistema: agrupamentos e alertas de validade e de estoque baixo.</summary>
public sealed class SystemServiceTests
{
    [Fact]
    public async Task QuantitiesGroupEntitiesAndCountExpiredAndLowStockAlerts()
    {
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"system-service-{Guid.NewGuid():N}")
            .Options);
        var today = DateTime.UtcNow.Date;
        context.Produtos.AddRange(
            Product(1, TipoProduto.Outro, quantity: 5, minimum: 1, expires: today.AddDays(-20)),
            Product(2, TipoProduto.Outro, quantity: 0, minimum: 2, expires: null),
            Product(3, TipoProduto.Outro, quantity: 9, minimum: 1, expires: today.AddDays(5)),
            Product(4, TipoProduto.Outro, quantity: 9, minimum: 1, expires: today.AddDays(90)));
        context.Usuarios.AddRange(
            User(1, NivelUsuario.Administrador),
            User(2, NivelUsuario.Mentor),
            User(3, NivelUsuario.Mentor));
        await context.SaveChangesAsync();
        using var unitOfWork = new UnitOfWork(context);

        var quantities = await new SystemService(unitOfWork).ObterQuantidadesDoSistema();

        Assert.Equal(4, quantities.Produtos["Total"]);
        Assert.Equal(4, quantities.Produtos[nameof(TipoProduto.Outro)]);
        Assert.Equal(1, quantities.Alertas["ProdutosVencidos"]);
        Assert.Equal(1, quantities.Alertas["ProdutosEmBaixa"]);
        Assert.Equal(2, quantities.Usuarios[nameof(NivelUsuario.Mentor)]);
        Assert.Equal(3, quantities.Usuarios["Total"]);
        Assert.Equal(0, quantities.Emprestimos["Total"]);
        Assert.Equal(0, quantities.TotalProdutosEmprestados);
    }

    private static Produto Product(int id, TipoProduto type, float quantity, float minimum, DateTime? expires) => new()
    {
        Id = id,
        NomeProduto = $"Produto sintético {id}",
        Tipo = type,
        Quantidade = quantity,
        QuantidadeMinima = minimum,
        Status = StatusProduto.Disponivel,
        DataValidade = expires
    };

    private static Usuario User(int id, NivelUsuario level) => new()
    {
        Id = id,
        NomeCompleto = $"Usuário sintético {id}",
        Email = $"system{id}@example.test",
        SenhaHash = "synthetic",
        TipoUsuario = TipoUsuario.Comum,
        NivelUsuario = level,
        Status = StatusUsuario.Habilitado
    };
}
