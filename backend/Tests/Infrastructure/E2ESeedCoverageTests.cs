using System.Reflection;
using E2ESeed;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Tests.Infrastructure;

public sealed class E2ESeedEntryPointTests
{
    private static readonly string[] HelpArguments = ["--help"];
    private static readonly string[] ScenarioArguments = ["--scenario", "entry-point"];

    [Fact]
    public async Task HelpReturnsSuccessWithoutEnvironmentOrDatabase()
    {
        var exitCode = await E2eSeedRunner.RunAsync(HelpArguments, new Dictionary<string, string?>());

        Assert.Equal(0, exitCode);
    }

    [Fact]
    public async Task UnreachableSyntheticDatabaseStopsBeforeAnyWrite()
    {
        // Host "db" só existe na rede do Compose; a porta 1 garante a recusa mesmo onde o nome resolve.
        var environment = E2ESeedEnvironment.Valid(
            "Host=db;Port=1;Database=lab_solos_e2e;Username=lab_solos_e2e;Password=synthetic-unreachable;Timeout=2");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            E2eSeedRunner.RunAsync(ScenarioArguments, environment));

        Assert.Equal("Não foi possível conectar ao banco sintético.", exception.Message);
    }

    [Theory]
    [InlineData("-starts-with-dash")]
    [InlineData("has space")]
    [InlineData("acentuação")]
    public void ScenarioMustBeASimpleIdentifier(string scenario)
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            SeedOptions.Parse(["--scenario", scenario], E2ESeedEnvironment.Valid()));

        Assert.Contains("identificador de cenário", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SeedOptions.AdminEmailVariable, null)]
    [InlineData(SeedOptions.MentorPasswordVariable, "   ")]
    public void PrimaryCredentialsAreRequired(string variable, string? value)
    {
        var environment = E2ESeedEnvironment.Valid();
        if (value is null)
            environment.Remove(variable);
        else
            environment[variable] = value;

        var exception = Assert.Throws<InvalidOperationException>(() =>
            SeedOptions.Parse(ScenarioArguments, environment));

        Assert.Equal($"Variável obrigatória ausente: {variable}.", exception.Message);
    }

    [Fact]
    public void BlankSecondPairValueIsTreatedAsAbsent()
    {
        var environment = E2ESeedEnvironment.Valid();
        environment[SeedOptions.SecondBorrowerEmailVariable] = " ";

        var options = SeedOptions.Parse(ScenarioArguments, environment);

        Assert.Equal("synthetic-second-borrower-entry-point@example.invalid", options.Credentials.SecondBorrowerEmail);
    }

    [Fact]
    public void CredentialsAreTrimmed()
    {
        var environment = E2ESeedEnvironment.Valid();
        environment[SeedOptions.AdminEmailVariable] = "  admin@example.invalid  ";

        var options = SeedOptions.Parse(ScenarioArguments, environment);

        Assert.Equal("admin@example.invalid", options.Credentials.AdminEmail);
    }
}

[CollectionDefinition(Name)]
public sealed class E2ESeedPostgreSqlGroup : ICollectionFixture<PostgreSqlContainerFixture>
{
    public const string Name = "E2E seed PostgreSQL";
}

/// <summary>
/// O <c>E2eSeedRunner</c> só aceita o host <c>db</c> do Compose, que não resolve fora dele.
/// Os passos de gravação são exercitados sobre o PostgreSQL de teste chamando, por reflexão,
/// as mesmas etapas privadas que <c>RunAsync</c> encadeia depois de conectar.
/// </summary>
[Collection(E2ESeedPostgreSqlGroup.Name)]
public sealed class E2ESeedCoverageTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    private static readonly string[] ScenarioArguments = ["--scenario", "seed-coverage"];
    private static readonly MethodInfo UpsertUsers = PrivateStep("UpsertUsersAsync");
    private static readonly MethodInfo UpsertProduct = PrivateStep("UpsertProductAsync");
    private readonly SeedOptions _options = SeedOptions.Parse(ScenarioArguments, E2ESeedEnvironment.Valid());
    private ScenarioIdentity Identity => ScenarioIdentity.FromScenario(_options.Scenario);

    public async Task InitializeAsync()
    {
        await database.RecreateEmptyDatabaseAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task FirstRunCreatesTheLinkedScenarioWithUsablePasswords()
    {
        await SeedAsync(_options.Credentials);

        await using var context = CreateContext();
        var users = await LoadScenarioUsersAsync(context);
        Assert.Equal(5, users.Count);
        var administrator = Assert.IsType<Administrador>(users[Identity.AdministratorId]);
        Assert.Equal((NivelUsuario.Administrador, TipoUsuario.Administrador), (administrator.NivelUsuario, administrator.TipoUsuario));
        AssertAcademic(users[Identity.MentorId], NivelUsuario.Mentor, responsibleId: null);
        AssertAcademic(users[Identity.BorrowerId], NivelUsuario.Mentorado, Identity.MentorId);
        AssertAcademic(users[Identity.SecondMentorId], NivelUsuario.Mentor, responsibleId: null);
        AssertAcademic(users[Identity.SecondBorrowerId], NivelUsuario.Mentorado, Identity.SecondMentorId);
        Assert.All(users.Values, user =>
        {
            Assert.Equal(StatusUsuario.Habilitado, user.Status);
            Assert.False(user.ExigeTrocaSenha);
            Assert.Equal(0, user.VersaoSessao);
        });
        AssertPassword(administrator, _options.Credentials.AdminPassword);
        AssertPassword(users[Identity.SecondBorrowerId], _options.Credentials.SecondBorrowerPassword);

        var product = await context.Produtos.AsNoTracking().SingleAsync(item => item.Id == Identity.ProductId);
        Assert.Equal($"E2E Product {Identity.Token}", product.NomeProduto);
        Assert.Equal((100f, 10f, StatusProduto.Disponivel, TipoProduto.Outro),
            (product.Quantidade, product.QuantidadeMinima, product.Status, product.Tipo));
    }

    [Fact]
    public async Task RerunRestoresTheScenarioWithoutDuplicatingRecords()
    {
        await SeedAsync(_options.Credentials);
        await using (var context = CreateContext())
        {
            var administrator = await context.Usuarios.SingleAsync(user => user.Id == Identity.AdministratorId);
            administrator.Status = StatusUsuario.Bloqueado;
            administrator.ExigeTrocaSenha = true;
            administrator.VersaoSessao = 9;
            var stock = await context.Produtos.SingleAsync(item => item.Id == Identity.ProductId);
            stock.Quantidade = 3;
            stock.QuantidadeMinima = 1;
            stock.Status = StatusProduto.Esgotado;
            await context.SaveChangesAsync();
        }

        // E-mails comparados sem diferenciar maiúsculas; a senha nova substitui a anterior.
        var rerun = _options.Credentials with
        {
            AdminEmail = _options.Credentials.AdminEmail.ToUpperInvariant(),
            AdminPassword = "Synthetic rerun admin password! 2026"
        };
        await SeedAsync(rerun);

        await using var verification = CreateContext();
        var users = await LoadScenarioUsersAsync(verification);
        Assert.Equal(5, users.Count);
        var restored = users[Identity.AdministratorId];
        Assert.Equal((StatusUsuario.Habilitado, false, 0L), (restored.Status, restored.ExigeTrocaSenha, restored.VersaoSessao));
        Assert.Equal(rerun.AdminEmail, restored.Email);
        AssertPassword(restored, rerun.AdminPassword);
        var product = await verification.Produtos.AsNoTracking().SingleAsync(item => item.Id == Identity.ProductId);
        Assert.Equal((100f, 10f, StatusProduto.Disponivel), (product.Quantidade, product.QuantidadeMinima, product.Status));
        Assert.Equal(1, await verification.Produtos.CountAsync(item => item.NomeProduto == product.NomeProduto));
    }

    [Fact]
    public async Task RefusesToTakeOverAUserIdentifierWithAnotherEmail()
    {
        await using (var context = CreateContext())
        {
            context.Administradores.Add(new Administrador
            {
                Id = Identity.AdministratorId,
                NomeCompleto = "Pessoa real",
                Email = "pessoa-real@example.test",
                SenhaHash = "hash-preservado"
            });
            await context.SaveChangesAsync();
        }

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => SeedAsync(_options.Credentials));

        Assert.Equal("O identificador determinístico já pertence a outro registro.", exception.Message);
        await AssertUntouchedForeignUserAsync("pessoa-real@example.test");
    }

    [Fact]
    public async Task RefusesToTakeOverAUserIdentifierOfAnotherKind()
    {
        await using (var context = CreateContext())
        {
            context.Academicos.Add(new Academico
            {
                Id = Identity.AdministratorId,
                NomeCompleto = "Acadêmico real",
                Email = _options.Credentials.AdminEmail,
                SenhaHash = "hash-preservado",
                Instituicao = "Instituição real"
            });
            await context.SaveChangesAsync();
        }

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => SeedAsync(_options.Credentials));

        Assert.Equal("O identificador determinístico já pertence a outro registro.", exception.Message);
        await AssertUntouchedForeignUserAsync(_options.Credentials.AdminEmail);
    }

    [Fact]
    public async Task RefusesToTakeOverAProductIdentifierAndWritesNothing()
    {
        await using (var context = CreateContext())
        {
            context.Produtos.Add(new Produto
            {
                Id = Identity.ProductId,
                NomeProduto = "Reagente real",
                Quantidade = 5,
                QuantidadeMinima = 1,
                Status = StatusProduto.EmUso,
                UltimaModificacao = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => SeedAsync(_options.Credentials));

        Assert.Equal("O identificador determinístico do produto já pertence a outro registro.", exception.Message);
        await using var verification = CreateContext();
        var product = await verification.Produtos.AsNoTracking().SingleAsync(item => item.Id == Identity.ProductId);
        Assert.Equal(("Reagente real", 5f, StatusProduto.EmUso), (product.NomeProduto, product.Quantidade, product.Status));
        Assert.Empty(await LoadScenarioUsersAsync(verification));
    }

    private AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);

    // Mesma sequência de RunAsync depois de CanConnectAsync: usuários, produto e um único SaveChanges.
    private async Task SeedAsync(SeedCredentials credentials)
    {
        await using var context = CreateContext();
        await InvokeAsync(UpsertUsers, context, Identity, credentials, new PasswordHasher<Usuario>(), CancellationToken.None);
        await InvokeAsync(UpsertProduct, context, Identity, CancellationToken.None);
        await context.SaveChangesAsync();
    }

    private async Task<Dictionary<int, Usuario>> LoadScenarioUsersAsync(AppDbContext context)
    {
        int[] ids =
        [
            Identity.AdministratorId, Identity.MentorId, Identity.BorrowerId,
            Identity.SecondMentorId, Identity.SecondBorrowerId
        ];
        return await context.Usuarios.AsNoTracking()
            .Where(user => ids.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id);
    }

    private async Task AssertUntouchedForeignUserAsync(string email)
    {
        await using var verification = CreateContext();
        var users = await LoadScenarioUsersAsync(verification);
        var foreign = Assert.Single(users).Value;
        Assert.Equal((Identity.AdministratorId, email, "hash-preservado"), (foreign.Id, foreign.Email, foreign.SenhaHash));
        Assert.False(await verification.Produtos.AnyAsync(item => item.Id == Identity.ProductId));
    }

    private void AssertAcademic(Usuario user, NivelUsuario level, int? responsibleId)
    {
        var academic = Assert.IsType<Academico>(user);
        Assert.Equal((level, TipoUsuario.Academico, responsibleId), (academic.NivelUsuario, academic.TipoUsuario, academic.ResponsavelId));
        Assert.Equal($"E2E Institution {Identity.Token}", academic.Instituicao);
    }

    private static void AssertPassword(Usuario user, string password) =>
        Assert.NotEqual(
            PasswordVerificationResult.Failed,
            new PasswordHasher<Usuario>().VerifyHashedPassword(user, user.SenhaHash, password));

    private static MethodInfo PrivateStep(string name) =>
        typeof(E2eSeedRunner).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException($"E2eSeedRunner.{name} não foi encontrado; revise este teste.");

    private static Task InvokeAsync(MethodInfo step, params object[] arguments) =>
        (Task)step.Invoke(null, arguments)!;
}

internal static class E2ESeedEnvironment
{
    public static Dictionary<string, string?> Valid(
        string connection = "Host=db;Database=lab_solos_e2e;Username=lab_solos_e2e;Password=synthetic-e2e-password") =>
        new()
        {
            [SeedOptions.EnvironmentVariable] = "E2E",
            [SeedOptions.ConnectionVariable] = connection,
            [SeedOptions.AdminEmailVariable] = "admin@example.invalid",
            [SeedOptions.AdminPasswordVariable] = "Synthetic E2E admin password! 2026",
            [SeedOptions.MentorEmailVariable] = "mentor@example.invalid",
            [SeedOptions.MentorPasswordVariable] = "Synthetic E2E mentor password! 2026",
            [SeedOptions.BorrowerEmailVariable] = "borrower@example.invalid",
            [SeedOptions.BorrowerPasswordVariable] = "Synthetic E2E borrower password! 2026"
        };
}
