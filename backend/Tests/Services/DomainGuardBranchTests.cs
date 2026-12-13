using System.Globalization;
using LabSolos_Server_DotNet8.DTOs.Auditoria;
using LabSolos_Server_DotNet8.DTOs.Lotes;
using LabSolos_Server_DotNet8.DTOs.Usuarios;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tests.Security;

namespace Tests.Services;

/// <summary>
/// Guardas de serviços de domínio: configuração obrigatória, catálogos versionados, validação estrutural
/// de usuários e lotes e serialização segura de CSV. Todos os dados são sintéticos.
/// </summary>
public sealed class DomainGuardBranchTests
{
    [Theory]
    [InlineData("Email:SmtpHost", null, "SMTP host")]
    [InlineData("Email:SmtpPort", "porta", "SMTP port")]
    [InlineData("Email:SmtpPort", null, "SMTP port")]
    [InlineData("Email:Usuario", null, "SMTP user")]
    [InlineData("Email:Senha", null, "SMTP password")]
    [InlineData("Email:De", null, "Sender address")]
    public async Task EmailServiceRefusesToSendWithIncompleteConfiguration(string key, string? value, string message)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Email:SmtpHost"] = "smtp.example.com",
            ["Email:SmtpPort"] = "587",
            ["Email:Usuario"] = "usuario-sintetico",
            ["Email:Senha"] = "senha-sintetica",
            ["Email:De"] = "origem@example.com",
            [key] = value
        };
        var sends = 0;
        var service = new EmailService(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            () => throw new InvalidOperationException("client must not be created"),
            (_, _) => sends++);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.EnviarEmailAsync("destino@example.com", "Assunto", "Corpo"));

        Assert.Contains(message, failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, sends);
    }

    [Fact]
    public void EmailServiceRequiresConfiguration()
    {
        Assert.Throws<ArgumentNullException>(() => new EmailService(null!));
    }

    [Fact]
    public void AuditQueryPolicyRequiresItsDependencies()
    {
        using var context = InMemoryContext();
        var admission = CreateAdmission(context);

        Assert.Throws<ArgumentNullException>(() => new AuditQueryPolicy(null!, admission));
        Assert.Throws<ArgumentNullException>(() => new AuditQueryPolicy(Mock.Of<IUnitOfWork>(), null!));
    }

    [Theory]
    [InlineData("=SOMA(1)", "\"'=SOMA(1)\"")]
    [InlineData("+1", "\"'+1\"")]
    [InlineData("-1", "\"'-1\"")]
    [InlineData("@alvo", "\"'@alvo\"")]
    [InlineData("\tTab", "\"'\tTab\"")]
    [InlineData("\rRetorno", "\"'\rRetorno\"")]
    [InlineData("", "\"\"")]
    [InlineData("Seguro \"citado\"", "\"Seguro \"\"citado\"\"\"")]
    public void CsvCellsNeutralizeFormulaPrefixesAndEscapeQuotes(string action, string expectedCell)
    {
        using var context = InMemoryContext();
        var policy = new AuditQueryPolicy(Mock.Of<IUnitOfWork>(), CreateAdmission(context));
        var item = new AuditLogProjectionDTO(
            9,
            "LoginFalhado",
            action,
            "Recurso",
            new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(-3)),
            "SemAtorValido",
            "Negado",
            true,
            "Conta",
            null,
            null,
            null,
            0,
            []);

        var line = policy.SerializarCsv([item]).Split(Environment.NewLine)[1];

        Assert.StartsWith($"9,\"LoginFalhado\",{expectedCell},\"Recurso\",\"2026-01-02T06:04:05.0000000+00:00\"", line, StringComparison.Ordinal);
        Assert.EndsWith(",true,\"Conta\",\"\",,,0", line, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownAuditEventCodeIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditoriaEventCatalog.Obter((CodigoEventoAuditoria)999));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("produto:42", true)]
    [InlineData("produto:42\n", true)]
    [InlineData("\n", false)]
    [InlineData("produto 42", false)]
    [InlineData("produto/42", false)]
    public void SafeResourceReferenceAcceptsOnlyTheBoundedAlphabet(string? reference, bool expected)
    {
        Assert.Equal(expected, AuditoriaEventCatalog.ReferenciaSegura(reference));
    }

    [Fact]
    public void SafeResourceReferenceHasALengthLimit()
    {
        Assert.True(AuditoriaEventCatalog.ReferenciaSegura(new string('a', 64)));
        Assert.False(AuditoriaEventCatalog.ReferenciaSegura(new string('a', 65)));
        Assert.True(AuditoriaEventCatalog.ReferenciaSegura(new string('a', 64) + "\n"));
    }

    public static TheoryData<string, int, AuditDetectionAxis, int, int, int> InvalidDetectionRules => new()
    {
        { " ", 1, AuditDetectionAxis.Conta, 60, 1, 1 },
        { "regra", 0, AuditDetectionAxis.Conta, 60, 1, 1 },
        { "regra", 1, AuditDetectionAxis.Conta, 0, 1, 1 },
        { "regra", 1, AuditDetectionAxis.Origem, 60, 0, 1 },
        { "regra", 1, AuditDetectionAxis.Origem, 60, 1, 0 }
    };

    [Theory]
    [MemberData(nameof(InvalidDetectionRules))]
    public void DetectionCatalogRejectsAnyInvalidRule(
        string name,
        int second,
        AuditDetectionAxis axis,
        int windowSeconds,
        int fifth,
        int sixth)
    {
        var rule = new AuditDetectionRule(name, second, axis, TimeSpan.FromSeconds(windowSeconds), fifth, sixth);
        var valid = new AuditDetectionRule("valida", 1, AuditDetectionAxis.Conta, TimeSpan.FromMinutes(1), 1, 2);

        Assert.Throws<ArgumentException>(() => new AuditDetectionService([valid, rule]));
    }

    [Fact]
    public void DetectionCatalogMustNotBeEmpty()
    {
        Assert.Throws<ArgumentException>(() => new AuditDetectionService(Array.Empty<AuditDetectionRule>()));
        Assert.Throws<ArgumentNullException>(() => new AuditDetectionService(null!));
    }

    [Fact]
    public void JwtServiceRequiresANonEmptyKey()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = string.Empty })
            .Build();

        Assert.Throws<InvalidOperationException>(() => new JwtService(configuration));
    }

    [Fact]
    public void UtilitiesParseEnumsAndDatesWithDefaultsAndErrors()
    {
        var utilities = new UtilitiesService();

        Assert.Equal(Cor.Branco, utilities.ValidarEnum("  ", "cor", Cor.Branco));
        Assert.Equal(Cor.Incolor, utilities.ValidarEnum("incolor", "cor", Cor.Branco));
        var invalidEnum = Assert.Throws<ArgumentException>(() => utilities.ValidarEnum("roxo-sintetico", "cor", Cor.Branco));
        Assert.Contains("'cor'", invalidEnum.Message, StringComparison.Ordinal);

        Assert.Null(utilities.ConverterParaDateTime(null));
        Assert.Null(utilities.ConverterParaDateTime(" "));
        var parsed = utilities.ConverterParaDateTime(
            new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Unspecified).ToString("O", CultureInfo.InvariantCulture));
        Assert.True(parsed.HasValue);
        var parsedValue = parsed.GetValueOrDefault();
        Assert.Equal(DateTimeKind.Utc, parsedValue.Kind);
        Assert.Equal(new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc), parsedValue);
        Assert.Throws<ArgumentException>(() => utilities.ConverterParaDateTime("data-invalida"));
    }

    [Fact]
    public void UserRegistrationWithoutEmailCityOrCourseReportsTheMissingFields()
    {
        var service = CreateUserService(new PasswordPolicy([]));
        var request = new AddUsuarioDTO
        {
            NomeCompleto = "Pessoa sintética",
            Email = string.Empty,
            Senha = "safe registration password",
            NivelUsuario = "Mentorado",
            TipoUsuario = "Academico",
            Instituicao = "IFPE",
            Cidade = null,
            Curso = null
        };

        var result = service.ValidarEstrutura(request);

        Assert.False(result.Validado);
        Assert.Equal(string.Empty, request.Email);
        Assert.Contains("cidade", result.Errors.Keys);
        Assert.Contains("curso", result.Errors.Keys);
    }

    [Fact]
    public void UserRegistrationWithoutInstitutionIsRejectedBeforeFieldChecks()
    {
        var request = new AddUsuarioDTO
        {
            NomeCompleto = "Pessoa sintética",
            Email = "pessoa@example.test",
            Senha = "safe registration password",
            NivelUsuario = "Mentor",
            TipoUsuario = "Academico",
            Instituicao = null,
            Cidade = "Belo Jardim",
            Curso = "ES"
        };

        var result = CreateUserService(new PasswordPolicy([])).ValidarEstrutura(request);

        Assert.False(result.Validado);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void PasswordRejectionWithoutCodeIsReportedWithoutHashing()
    {
        var policy = new Mock<IPasswordPolicy>();
        policy.Setup(item => item.Validate(It.IsAny<string?>())).Returns(new PasswordPolicyResult(false, null));
        var hasher = new Mock<IPasswordHasher<Usuario>>(MockBehavior.Strict);
        var user = new Usuario
        {
            NomeCompleto = "Pessoa sintética",
            Email = "pessoa@example.test",
            SenhaHash = "inalterado"
        };

        var result = CreateUserService(policy.Object, hasher.Object).PrepararSenhaCadastro(user, "fraca");

        Assert.False(result.IsValid);
        Assert.Null(result.Code);
        Assert.Equal("inalterado", user.SenhaHash);
    }

    [Theory]
    [InlineData("pesoMolecular", float.NaN)]
    [InlineData("pesoMolecular", float.PositiveInfinity)]
    [InlineData("pesoMolecular", 0f)]
    [InlineData("densidade", -1f)]
    public void ChemicalLotRejectsNonPositiveOrNonFiniteOptionalMeasures(string field, float value)
    {
        var dto = ChemicalLot();
        if (field == "pesoMolecular")
            dto.PesoMolecular = value;
        else
            dto.Densidade = value;

        var result = new LoteService(NullLogger<LoteService>.Instance).ValidarEstruturaLote(dto);

        Assert.False(result.Validado);
        Assert.Equal([field], result.ErrosPorCampo!.Keys);
    }

    [Theory]
    [InlineData("Indefinido")]
    [InlineData("NaoAplicavel")]
    [InlineData("Grama,Litro")]
    [InlineData(" 1")]
    [InlineData("Parsec")]
    [InlineData("")]
    public void ChemicalLotRejectsPlaceholderOrMalformedUnits(string unit)
    {
        var dto = ChemicalLot();
        dto.UnidadeMedida = unit;

        var result = new LoteService(NullLogger<LoteService>.Instance).ValidarEstruturaLote(dto);

        Assert.False(result.Validado);
        Assert.Equal(["unidadeMedida"], result.ErrosPorCampo!.Keys);
    }

    [Fact]
    public void ChemicalLotAcceptsPositiveOptionalMeasures()
    {
        var dto = ChemicalLot();
        dto.PesoMolecular = 58.44f;
        dto.Densidade = 2.16f;

        Assert.True(new LoteService(NullLogger<LoteService>.Instance).ValidarEstruturaLote(dto).Validado);
    }

    private static LabSolos_Server_DotNet8.Data.Context.AppDbContext InMemoryContext() => new(
        new DbContextOptionsBuilder<LabSolos_Server_DotNet8.Data.Context.AppDbContext>()
            .UseInMemoryDatabase($"domain-guards-{Guid.NewGuid():N}")
            .Options);

    private static OperationAdmissionPolicy CreateAdmission(LabSolos_Server_DotNet8.Data.Context.AppDbContext context) => new(
        SecurityScenario.Throttle(context, TimeProvider.System),
        SecurityScenario.KeyFactory(),
        NullLogger<OperationAdmissionPolicy>.Instance);

    private static UsuarioService CreateUserService(
        IPasswordPolicy policy,
        IPasswordHasher<Usuario>? hasher = null) => new(
        NullLogger<UsuarioService>.Instance,
        policy,
        hasher ?? Mock.Of<IPasswordHasher<Usuario>>());

    private static AddLoteDTO ChemicalLot() => new()
    {
        CodigoLote = "Lote-Sintetico",
        ProdutoIds = [10],
        QuantidadeLote = 1,
        NomeProduto = "Reagente sintético",
        Tipo = "Quimico",
        Quantidade = 10,
        QuantidadeMinima = 1,
        LocalizacaoProduto = "Prateleira sintética",
        DataFabricacao = "2026-01-01",
        DataValidade = "2027-01-01",
        UnidadeMedida = "Grama",
        EstadoFisico = "Solido",
        Cor = "Incolor",
        Odor = "Inodoro",
        Grupo = "Outros",
        FormulaQuimica = "NaCl"
    };
}
