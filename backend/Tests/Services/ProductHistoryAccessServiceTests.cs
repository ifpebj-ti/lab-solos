using System.Globalization;
using System.Security.Claims;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.EntityFrameworkCore;

namespace Tests.Services;

public sealed class ProductHistoryAccessServiceTests
{
    private const int ProductId = 50;
    private static readonly DateTime FirstOutflow = new(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc);
    private static readonly int[] AdministratorLoanIds = [104, 103, 102, 101, 100];
    private static readonly int[] MentorLoanIds = [104, 102, 101];
    private static readonly int[] MenteeLoanIds = [104, 102];
    private static readonly int[] UnrelatedMenteeLoanIds = [103];

    [Fact]
    public async Task InvalidProductAndUntrustedOrAmbiguousSubjectsDoNotRevealHistory()
    {
        await using var context = CreateContext();
        var service = CreateService(context);
        var validPrincipal = Principal("1");

        Assert.Null(await service.GetHistoryAsync(0, validPrincipal));
        Assert.Null(await service.GetHistoryAsync(ProductId, null));
        Assert.Null(await service.GetHistoryAsync(ProductId, Principal("1", authenticated: false)));
        Assert.Null(await service.GetHistoryAsync(ProductId, Principal()));
        Assert.Null(await service.GetHistoryAsync(ProductId, Principal("not-an-id")));
        Assert.Null(await service.GetHistoryAsync(ProductId, Principal("0")));
        Assert.Null(await service.GetHistoryAsync(ProductId, Principal("1", "2")));
        Assert.Null(await service.GetHistoryAsync(ProductId, Principal("1")));
    }

    [Fact]
    public async Task HistoryUsesLiveRoleScopeAndHidesRequesterNamesOutsideTheAuthorizedMentorView()
    {
        await using var context = CreateContext();
        await SeedHistoryScenarioAsync(context);
        var service = CreateService(context);

        var administrator = await service.GetHistoryAsync(ProductId, Principal("1"));
        Assert.NotNull(administrator);
        Assert.Equal("Produto de histórico", administrator.NomeProduto);
        Assert.Equal(nameof(TipoProduto.Quimico), administrator.TipoProduto);
        Assert.Equal(nameof(UnidadeMedida.Grama), administrator.UnidadeMedida);
        Assert.Equal(5, administrator.TotalEmprestimos);
        Assert.Equal(15m, administrator.TotalQuantidadeEmprestada);
        Assert.Equal(AdministratorLoanIds,
            administrator.Historico.Select(line => line.EmprestimoId).ToArray());
        Assert.Equal("Solicitante admin", RequesterName(administrator, 100));
        Assert.Equal("Mentor responsável", RequesterName(administrator, 101));
        Assert.Equal("Mentorada vinculada", RequesterName(administrator, 102));
        Assert.Equal("Mentorada externa", RequesterName(administrator, 103));
        Assert.Equal("Mentorada vinculada", RequesterName(administrator, 104));

        var jwtSubject = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "display-only"),
            new Claim("sub", "1")
        ], "synthetic"));
        Assert.NotNull(await service.GetHistoryAsync(ProductId, jwtSubject));

        var mentor = await service.GetHistoryAsync(ProductId, Principal("2"));
        Assert.NotNull(mentor);
        Assert.Equal(3, mentor.TotalEmprestimos);
        Assert.Equal(10m, mentor.TotalQuantidadeEmprestada);
        Assert.Equal(MentorLoanIds, mentor.Historico.Select(line => line.EmprestimoId).ToArray());
        Assert.Null(RequesterName(mentor, 101));
        Assert.Equal("Mentorada vinculada", RequesterName(mentor, 102));
        Assert.Equal("Mentorada vinculada", RequesterName(mentor, 104));

        var mentee = await service.GetHistoryAsync(ProductId, Principal("3"));
        Assert.NotNull(mentee);
        Assert.Equal(2, mentee.TotalEmprestimos);
        Assert.Equal(8m, mentee.TotalQuantidadeEmprestada);
        Assert.Equal(MenteeLoanIds, mentee.Historico.Select(line => line.EmprestimoId).ToArray());
        Assert.All(mentee.Historico, line => Assert.Null(line.SolicitanteNome));

        var unrelatedMentee = await service.GetHistoryAsync(ProductId, Principal("4"));
        Assert.NotNull(unrelatedMentee);
        Assert.Equal(UnrelatedMenteeLoanIds, unrelatedMentee.Historico.Select(line => line.EmprestimoId).ToArray());
        Assert.Null(RequesterName(unrelatedMentee, 103));
    }

    [Theory]
    [InlineData(6, StatusUsuario.Bloqueado, NivelUsuario.Administrador)]
    [InlineData(7, StatusUsuario.Habilitado, NivelUsuario.Comum)]
    public async Task DisabledOrUnsupportedActorsCannotReadHistory(
        int actorId,
        StatusUsuario status,
        NivelUsuario level)
    {
        await using var context = CreateContext();
        context.Usuarios.Add(User(actorId, "Usuário sem acesso", level, status));
        context.Produtos.Add(Product());
        await context.SaveChangesAsync();

        var result = await CreateService(context).GetHistoryAsync(
            ProductId,
            Principal(actorId.ToString(CultureInfo.InvariantCulture)));

        Assert.Null(result);
    }

    [Fact]
    public async Task ActiveAdministratorGetsEmptyHistoryForUnknownProductAndForProductWithoutOutflows()
    {
        await using var context = CreateContext();
        context.Usuarios.Add(User(1, "Administrador", NivelUsuario.Administrador));
        context.Produtos.Add(Product());
        await context.SaveChangesAsync();
        var service = CreateService(context);
        var principal = Principal("1");

        Assert.Null(await service.GetHistoryAsync(404, principal));
        var empty = await service.GetHistoryAsync(ProductId, principal);

        Assert.NotNull(empty);
        Assert.Empty(empty.Historico);
        Assert.Equal(0, empty.TotalEmprestimos);
        Assert.Equal(0m, empty.TotalQuantidadeEmprestada);
    }

    [Fact]
    public async Task MentorWithoutAProductRelatedLoanCannotReadItsHistory()
    {
        await using var context = CreateContext();
        context.Usuarios.Add(User(8, "Mentor sem empréstimo", NivelUsuario.Mentor));
        context.Produtos.Add(Product());
        await context.SaveChangesAsync();

        var result = await CreateService(context).GetHistoryAsync(ProductId, Principal("8"));

        Assert.Null(result);
    }

    private static async Task SeedHistoryScenarioAsync(AppDbContext context)
    {
        var administrator = User(1, "Solicitante admin", NivelUsuario.Administrador);
        var mentor = User(2, "Mentor responsável", NivelUsuario.Mentor);
        var mentee = User(3, "Mentorada vinculada", NivelUsuario.Mentorado, responsibleId: mentor.Id);
        var peer = User(4, "Mentorada externa", NivelUsuario.Mentorado);
        var product = Product();

        var loans = new[]
        {
            Loan(100, administrator, StatusEmprestimo.Aprovado, FirstOutflow),
            Loan(101, mentor, StatusEmprestimo.Aprovado, FirstOutflow.AddHours(1)),
            Loan(102, mentee, StatusEmprestimo.Aprovado, FirstOutflow.AddHours(2)),
            Loan(103, peer, StatusEmprestimo.Aprovado, FirstOutflow.AddHours(3)),
            Loan(104, mentee, StatusEmprestimo.Aprovado, FirstOutflow.AddHours(4)),
            Loan(105, mentee, StatusEmprestimo.Aprovado, approvalTime: null),
            Loan(106, mentee, StatusEmprestimo.Rejeitado, approvalTime: null)
        };

        var quantities = new[] { 1, 2, 3, 4, 5, 6, 7 };
        for (var index = 0; index < loans.Length; index++)
        {
            var link = new ProdutoEmprestado
            {
                EmprestimoId = loans[index].Id,
                Emprestimo = loans[index],
                ProdutoId = product.Id,
                Produto = product,
                Quantidade = quantities[index]
            };
            loans[index].Produtos.Add(link);
            product.ProdutoEmprestado.Add(link);
        }

        context.Usuarios.AddRange(administrator, mentor, mentee, peer);
        context.Produtos.Add(product);
        context.Emprestimos.AddRange(loans);

        foreach (var index in new[] { 0, 1, 2, 3 })
        {
            context.MovimentacoesEstoque.Add(Movement(
                loans[index], product, administrator, quantities[index], TipoMovimentacaoEstoque.SaidaEmprestimo,
                loans[index].DataAprovacao!.Value));
        }

        context.MovimentacoesEstoque.Add(Movement(
            loans[2], product, administrator, quantities[2], TipoMovimentacaoEstoque.DevolucaoEmprestimo,
            FirstOutflow.AddDays(1)));
        context.MovimentacoesEstoque.Add(Movement(
            loans[4], product, administrator, quantities[4], TipoMovimentacaoEstoque.DevolucaoEmprestimo,
            FirstOutflow.AddDays(2)));

        await context.SaveChangesAsync();
    }

    private static ProductHistoryAccessService CreateService(AppDbContext context) =>
        new(context, new ProductEffectiveOutflowQuery(context));

    private static AppDbContext CreateContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ProductHistoryAccessServiceTests-{Guid.NewGuid():N}")
            .Options);

    private static ClaimsPrincipal Principal(params string[] subjectValues) => Principal(subjectValues, true);

    private static ClaimsPrincipal Principal(string subjectValue, bool authenticated) =>
        Principal([subjectValue], authenticated);

    private static ClaimsPrincipal Principal(string[] subjectValues, bool authenticated = true)
    {
        var claims = subjectValues.Select(value => new Claim(ClaimTypes.NameIdentifier, value));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "synthetic" : null));
    }

    private static string? RequesterName(
        LabSolos_Server_DotNet8.DTOs.Produtos.HistoricoSaidaProdutoResponseDTO history,
        int loanId) => history.Historico.Single(line => line.EmprestimoId == loanId).SolicitanteNome;

    private static Usuario User(
        int id,
        string name,
        NivelUsuario level,
        StatusUsuario status = StatusUsuario.Habilitado,
        int? responsibleId = null) => new()
    {
        Id = id,
        NomeCompleto = name,
        Email = $"history-{id}@example.test",
        SenhaHash = "synthetic-hash",
        NivelUsuario = level,
        Status = status,
        ResponsavelId = responsibleId
    };

    private static Quimico Product() => new()
    {
        Id = ProductId,
        NomeProduto = "Produto de histórico",
        Quantidade = 20,
        QuantidadeMinima = 1,
        UnidadeMedida = UnidadeMedida.Grama,
        Status = StatusProduto.Disponivel,
        Cor = Cor.Incolor,
        Odor = Odor.Inodoro,
        Grupo = Grupo.Outros
    };

    private static Emprestimo Loan(
        int id,
        Usuario requester,
        StatusEmprestimo status,
        DateTime? approvalTime) => new()
    {
        Id = id,
        SolicitanteId = requester.Id,
        Solicitante = requester,
        DataRealizacao = FirstOutflow.AddDays(-1),
        DataAprovacao = approvalTime,
        Status = status
    };

    private static MovimentacaoEstoque Movement(
        Emprestimo loan,
        Produto product,
        Usuario actor,
        int quantity,
        TipoMovimentacaoEstoque type,
        DateTime instant) => new()
    {
        EmprestimoId = loan.Id,
        Emprestimo = loan,
        ProdutoId = product.Id,
        Produto = product,
        AtorId = actor.Id,
        Ator = actor,
        Quantidade = quantity,
        Instante = instant,
        Tipo = type
    };
}
