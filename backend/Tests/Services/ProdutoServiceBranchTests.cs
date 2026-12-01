using System.Security.Claims;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.DTOs.Produtos;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Tests.Services;

public sealed class ProdutoServiceBranchTests
{
    private static readonly DateOnly Today = new(2026, 11, 30);
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 16, 45, 0, TimeSpan.Zero);
    private static readonly string[] EditablePaths =
    [
        "/nomeproduto", "/quantidade", "/quantidademinima", "/fornecedor",
        "/localizacaoproduto", "/datafabricacao", "/datavalidade", "/status"
    ];
    private static readonly string[] RemovablePaths = ["/fornecedor", "/datafabricacao", "/datavalidade"];

    [Fact]
    public void StockAndExpiryAlertsIncludeOnlyApplicableReasons()
    {
        var service = CreateService();
        var lowStockNearExpiry = Product(quantity: 0.5f, minimum: 1, expiration: Today.AddDays(10));
        var stockedWithoutExpiry = Product(quantity: 1, minimum: 1, expiration: null);
        var stockedBeyondWindow = Product(quantity: 2, minimum: 1, expiration: Today.AddDays(11));

        Assert.Equal(
            new[] { ProdutoAlertaDTO.MotivoEstoqueAbaixoMinimo, ProdutoAlertaDTO.MotivoValidade },
            service.CalcularMotivosAlerta(lowStockNearExpiry, Today));
        Assert.Empty(service.CalcularMotivosAlerta(stockedWithoutExpiry, Today));
        Assert.Empty(service.CalcularMotivosAlerta(stockedBeyondWindow, Today));
    }

    [Theory]
    [InlineData("tipo-invalido", null, null, null)]
    [InlineData("Outro", "2026-01-01", null, null)]
    [InlineData("Quimico", "data-invalida", null, null)]
    [InlineData("Quimico", "2026-11-30", null, null)]
    [InlineData("Quimico", "2026-12-01", null, null)]
    [InlineData("Quimico", "2026-11-29", null, "2026-11-29")]
    [InlineData("Quimico", "2026-11-29", "2026-11-28", "2026-11-29")]
    [InlineData("Quimico", "2026-11-29", "2026-11-29", null)]
    [InlineData("Quimico", "2026-11-29", "invalid", "2026-11-29")]
    public void ExpiredDateRequiresExactConfirmationOnlyForPastChemicalDates(
        string type,
        string? expiration,
        string? confirmation,
        string? expectedRequirementDate)
    {
        var dto = ProductDto(type, expiration);
        dto.DataValidadeConfirmada = confirmation;
        var result = CreateService().AvaliarConfirmacaoValidade(dto);

        if (expectedRequirementDate is null)
        {
            Assert.Null(result);
            return;
        }

        Assert.Equal(DateOnly.ParseExact(expectedRequirementDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), result!.DataValidade);
        Assert.Equal(Today, result.DiaCivil);
    }

    [Fact]
    public void PatchPathPoliciesRecognizeEveryEditableAndRemovableField()
    {
        Assert.All(EditablePaths, path => Assert.True(ProdutoService.CampoEditavel(path), path));
        Assert.False(ProdutoService.CampoEditavel("/catmat"));
        Assert.All(RemovablePaths, path => Assert.True(ProdutoService.CampoRemovivel(path), path));
        Assert.False(ProdutoService.CampoRemovivel("/nomeproduto"));
    }

    [Theory]
    [InlineData("/nomeproduto", "nomeProduto")]
    [InlineData("/datafabricacao", "dataFabricacao")]
    [InlineData("/datavalidade", "dataValidade")]
    public void PatchErrorsUsePublicFieldNamesForKnownPaths(string path, string expected)
    {
        Assert.Equal(expected, ProdutoService.CampoDeErro(path));
    }

    [Fact]
    public void PatchValidationRejectsInvalidNameAndUnknownField()
    {
        var whitespaceName = ValidPatch();
        whitespaceName.NomeProduto = "  ";
        Assert.Contains("nomeProduto", Validate(whitespaceName, "/nomeproduto").Keys);

        var oversizedName = ValidPatch();
        oversizedName.NomeProduto = new string('x', 256);
        Assert.Contains("nomeProduto", Validate(oversizedName, "/nomeproduto").Keys);

        var unknownPath = Validate(ValidPatch(), "/inventado");
        Assert.Contains("inventado", unknownPath.Keys);
    }

    [Fact]
    public void PatchValidationRejectsMissingNonFiniteAndNegativeQuantities()
    {
        foreach (var candidate in new[]
                 {
                     PatchWithQuantity(null),
                     PatchWithQuantity(float.NaN),
                     PatchWithQuantity(float.PositiveInfinity),
                     PatchWithQuantity(-0.01f)
                 })
        {
            Assert.Contains("quantidade", Validate(candidate, "/quantidade").Keys);
        }

        foreach (var candidate in new[]
                 {
                     PatchWithMinimum(null),
                     PatchWithMinimum(float.NegativeInfinity),
                     PatchWithMinimum(-1)
                 })
        {
            Assert.Contains("quantidadeMinima", Validate(candidate, "/quantidademinima").Keys);
        }

        var zeroQuantity = PatchWithQuantity(0);
        Assert.Empty(Validate(zeroQuantity, "/quantidade"));
        var zeroMinimum = PatchWithMinimum(0);
        Assert.Empty(Validate(zeroMinimum, "/quantidademinima"));
    }

    [Fact]
    public void PatchValidationChecksOptionalTextCivilDatesAndStatus()
    {
        var oversizedSupplier = ValidPatch();
        oversizedSupplier.Fornecedor = new string('f', 256);
        Assert.Contains("fornecedor", Validate(oversizedSupplier, "/fornecedor").Keys);
        oversizedSupplier.Fornecedor = null;
        Assert.Empty(Validate(oversizedSupplier, "/fornecedor"));

        var missingLocation = ValidPatch();
        missingLocation.LocalizacaoProduto = null;
        Assert.Contains("localizacaoProduto", Validate(missingLocation, "/localizacaoproduto").Keys);
        var oversizedLocation = ValidPatch();
        oversizedLocation.LocalizacaoProduto = new string('l', 256);
        Assert.Contains("localizacaoProduto", Validate(oversizedLocation, "/localizacaoproduto").Keys);

        foreach (var field in new[] { "/datafabricacao", "/datavalidade" })
        {
            var candidate = ValidPatch();
            if (field == "/datafabricacao") candidate.DataFabricacao = "31/11/2026";
            else candidate.DataValidade = "31/11/2026";
            Assert.NotEmpty(Validate(candidate, field));

            if (field == "/datafabricacao") candidate.DataFabricacao = null;
            else candidate.DataValidade = null;
            Assert.Empty(Validate(candidate, field));
        }

        var invalidStatus = ValidPatch();
        invalidStatus.Status = "inexistente";
        Assert.Contains("status", Validate(invalidStatus, "/status").Keys);
        var caseInsensitiveStatus = ValidPatch();
        caseInsensitiveStatus.Status = "disponivel";
        Assert.Empty(Validate(caseInsensitiveStatus, "/status"));
    }

    [Fact]
    public async Task HistoryWrapperReturnsConfiguredResultAndRethrowsMissingConfiguration()
    {
        await using var context = CreateContext();
        var configuredService = CreateService(historyAccess: new ProductHistoryAccessService(
            context, new ProductEffectiveOutflowQuery(context)));
        var missingService = CreateService();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "1")], "synthetic"));

        Assert.Null(await configuredService.ObterHistoricoSaidaProdutoAsync(50, principal, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            missingService.ObterHistoricoSaidaProdutoAsync(50, principal, CancellationToken.None));
    }

    private static ProdutoService CreateService(ProductHistoryAccessService? historyAccess = null) =>
        new(NullLogger<ProdutoService>.Instance, CreateCivilDay(), historyAccess);

    private static ProductCivilDay CreateCivilDay() => new(
        new FixedTimeProvider(Now),
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Products:TimeZone"] = "UTC" })
            .Build());

    private static AppDbContext CreateContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ProdutoServiceBranchTests-{Guid.NewGuid():N}")
            .Options);

    private static ClaimsPrincipal Principal() => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, "1")], "synthetic"));

    private static Produto Product(float quantity, float minimum, DateOnly? expiration) => new()
    {
        NomeProduto = "Produto sintético",
        Quantidade = quantity,
        QuantidadeMinima = minimum,
        DataValidade = expiration?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        Status = StatusProduto.Disponivel
    };

    private static AddProdutoDTO ProductDto(string type, string? expiration) => new()
    {
        NomeProduto = "Químico sintético",
        Tipo = type,
        Quantidade = 2,
        QuantidadeMinima = 1,
        DataValidade = expiration,
        Grupo = nameof(Grupo.Outros)
    };

    private static ProdutoDTOPatchRequest ValidPatch() => new()
    {
        NomeProduto = "Produto válido",
        Quantidade = 2,
        QuantidadeMinima = 1,
        Fornecedor = "Fornecedor sintético",
        LocalizacaoProduto = "Armário sintético",
        DataFabricacao = "2026-01-01",
        DataValidade = "2027-01-01",
        Status = nameof(StatusProduto.Disponivel)
    };

    private static ProdutoDTOPatchRequest PatchWithQuantity(float? quantity)
    {
        var candidate = ValidPatch();
        candidate.Quantidade = quantity;
        return candidate;
    }

    private static ProdutoDTOPatchRequest PatchWithMinimum(float? minimum)
    {
        var candidate = ValidPatch();
        candidate.QuantidadeMinima = minimum;
        return candidate;
    }

    private static Dictionary<string, string[]> Validate(ProdutoDTOPatchRequest candidate, string path) =>
        ProdutoService.ValidarAlteracoesExplicitas(candidate, new HashSet<string>(StringComparer.Ordinal) { path });

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
