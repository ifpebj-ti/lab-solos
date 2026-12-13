using System.Data.Common;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Tests.Infrastructure;

namespace Tests.Security;

[Collection(SecurityPostgreSqlGroup.Name)]
public sealed class SessaoServiceBranchTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    private readonly ControlledTimeProvider _clock = new(SecurityScenario.Instant);

    public Task InitializeAsync() => SecurityDatabase.EnsureMigratedAsync(database);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task CookieValidationAcceptsALiveSessionAndRejectsAnUnknownIdentifier()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var created = await CreateSessionAsync(user, "jwt-cookie");

        await using var context = SecurityDatabase.CreateContext(database);
        var service = new SessaoService(context, _clock);
        var validated = await service.ValidarCookieAsync(created.Identificador, CancellationToken.None);
        var unknown = await service.ValidarCookieAsync("unknown-cookie-value", CancellationToken.None);

        Assert.NotNull(validated);
        Assert.Equal(user.Id, validated.UsuarioId);
        Assert.Equal(created.SessaoId, validated.Id);
        Assert.Null(unknown);
    }

    [Fact]
    public async Task JwtValidationReportsMissingRegistration()
    {
        await using var context = SecurityDatabase.CreateContext(database);
        var service = new SessaoService(context, _clock);

        var result = await service.ValidarJwtAsync("missing-jwt", 1, 1, "Comum", false, CancellationToken.None);

        Assert.Equal(SessaoJwtStatus.SemRegistro, result.Status);
        Assert.Null(result.Sessao);
    }

    [Theory]
    [InlineData(1, 0, "Comum", true)]
    [InlineData(0, 1, "Comum", true)]
    [InlineData(0, 0, "Administrador", true)]
    [InlineData(0, 0, "Comum", false)]
    public async Task JwtValidationRejectsClaimsThatDivergeFromTheStoredSession(
        int userOffset,
        long versionOffset,
        string role,
        bool passwordChangeRequired)
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var jwtId = $"jwt-{Guid.NewGuid():N}";
        await CreateSessionAsync(user, jwtId);

        await using var context = SecurityDatabase.CreateContext(database);
        var result = await new SessaoService(context, _clock).ValidarJwtAsync(
            jwtId,
            user.Id + userOffset,
            user.VersaoSessao + versionOffset,
            role,
            passwordChangeRequired,
            CancellationToken.None);

        Assert.Equal(SessaoJwtStatus.Invalida, result.Status);
        Assert.Null(result.Sessao);
    }

    [Fact]
    public async Task JwtValidationAcceptsMatchingClaimsAndRejectsARevokedSession()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var jwtId = $"jwt-{Guid.NewGuid():N}";
        await CreateSessionAsync(user, jwtId);

        await using var context = SecurityDatabase.CreateContext(database);
        var service = new SessaoService(context, _clock);
        var valid = await service.ValidarJwtAsync(jwtId, user.Id, user.VersaoSessao, "Comum", true, CancellationToken.None);
        await service.RevogarAsync(null, null, jwtId, CancellationToken.None);
        var revoked = await service.ValidarJwtAsync(jwtId, user.Id, user.VersaoSessao, "Comum", true, CancellationToken.None);

        Assert.Equal(SessaoJwtStatus.Valida, valid.Status);
        Assert.NotNull(valid.Sessao);
        Assert.Equal(SessaoJwtStatus.Invalida, revoked.Status);
        Assert.Null(revoked.Sessao);
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("version")]
    [InlineData("idle")]
    [InlineData("absolute")]
    public async Task CookieValidationRejectsSessionsThatAreNoLongerUsable(string condition)
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var created = await CreateSessionAsync(user, $"jwt-{Guid.NewGuid():N}");
        switch (condition)
        {
            case "disabled":
                await SecurityDatabase.ExecuteAsync(database,
                    $"UPDATE \"Usuarios\" SET \"Status\" = {(int)StatusUsuario.Desabilitado} WHERE \"Id\" = {user.Id};");
                break;
            case "version":
                await SecurityDatabase.ExecuteAsync(database,
                    $"UPDATE \"Usuarios\" SET \"VersaoSessao\" = \"VersaoSessao\" + 1 WHERE \"Id\" = {user.Id};");
                break;
            case "idle":
                _clock.Advance(SessaoService.InatividadeMaxima);
                break;
            case "absolute":
                await SecurityDatabase.ExecuteAsync(database,
                    $"UPDATE \"SessoesAutenticacao\" SET \"ExpiraEmUtc\" = \"CriadaEmUtc\" + interval '1 minute' WHERE \"Id\" = '{created.SessaoId}';");
                _clock.Advance(TimeSpan.FromMinutes(1));
                break;
        }

        await using var context = SecurityDatabase.CreateContext(database);
        var validated = await new SessaoService(context, _clock).ValidarCookieAsync(
            created.Identificador,
            CancellationToken.None);

        Assert.Null(validated);
    }

    [Fact]
    public async Task CookieValidationFailsClosedWhenTheSessionIsRevokedBetweenReadAndTouch()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var created = await CreateSessionAsync(user, $"jwt-{Guid.NewGuid():N}");
        var interceptor = new RevokeBeforeTouchInterceptor(database, created.SessaoId);
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(database.ConnectionString)
            .AddInterceptors(interceptor)
            .Options);

        var validated = await new SessaoService(context, _clock).ValidarCookieAsync(
            created.Identificador,
            CancellationToken.None);

        Assert.True(interceptor.Revoked);
        Assert.Null(validated);
    }

    [Fact]
    public async Task RenewalRotatesALiveSessionAndRejectsMissingOrRevokedSessions()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var created = await CreateSessionAsync(user, $"jwt-{Guid.NewGuid():N}");

        await using var context = SecurityDatabase.CreateContext(database);
        var service = new SessaoService(context, _clock);
        var missing = await service.RenovarAsync(Guid.NewGuid(), "renewed-missing", CancellationToken.None);
        var renewed = await service.RenovarAsync(created.SessaoId, $"jwt-{Guid.NewGuid():N}", CancellationToken.None);
        var repeated = await service.RenovarAsync(created.SessaoId, $"jwt-{Guid.NewGuid():N}", CancellationToken.None);

        Assert.Null(missing);
        Assert.NotNull(renewed);
        Assert.NotEqual(created.SessaoId, renewed.SessaoId);
        Assert.Null(repeated);
    }

    [Fact]
    public async Task RenewalReturnsNullWhenAConcurrentRevisionWinsTheRace()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var created = await CreateSessionAsync(user, $"jwt-{Guid.NewGuid():N}");
        var interceptor = new ConcurrentRevisionInterceptor(database, created.SessaoId);
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(database.ConnectionString)
            .AddInterceptors(interceptor)
            .Options);

        var renewed = await new SessaoService(context, _clock).RenovarAsync(
            created.SessaoId,
            $"jwt-{Guid.NewGuid():N}",
            CancellationToken.None);

        Assert.True(interceptor.Applied);
        Assert.Null(renewed);
        Assert.Empty(context.ChangeTracker.Entries());
        var activeSessions = await SecurityDatabase.ScalarAsync(database,
            $"SELECT COUNT(*) FROM \"SessoesAutenticacao\" WHERE \"UsuarioId\" = {user.Id};");
        Assert.Equal(1L, activeSessions);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("cookie")]
    [InlineData("jwt")]
    public async Task RevocationAcceptsEachSupportedSelector(string selector)
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var jwtId = $"jwt-{Guid.NewGuid():N}";
        var created = await CreateSessionAsync(user, jwtId);

        await using var context = SecurityDatabase.CreateContext(database);
        var service = new SessaoService(context, _clock);
        await service.RevogarAsync(
            selector == "id" ? created.SessaoId : null,
            selector == "cookie" ? created.Identificador : " ",
            selector == "jwt" ? jwtId : null,
            CancellationToken.None);

        Assert.Null(await service.ValidarCookieAsync(created.Identificador, CancellationToken.None));
    }

    [Fact]
    public async Task RevocationWithoutSelectorsChangesNothing()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var created = await CreateSessionAsync(user, $"jwt-{Guid.NewGuid():N}");

        await using var context = SecurityDatabase.CreateContext(database);
        var service = new SessaoService(context, _clock);
        await service.RevogarAsync(null, " ", "", CancellationToken.None);

        Assert.NotNull(await service.ValidarCookieAsync(created.Identificador, CancellationToken.None));
    }

    private async Task<SessaoCriada> CreateSessionAsync(Usuario user, string jwtId)
    {
        await using var context = SecurityDatabase.CreateContext(database);
        return await new SessaoService(context, _clock).CriarAsync(
            user.Id,
            user.VersaoSessao,
            jwtId,
            CancellationToken.None);
    }

    /// <summary>Revoga a sessão em outra conexão imediatamente antes do UPDATE de atividade.</summary>
    private sealed class RevokeBeforeTouchInterceptor(IPostgreSqlDatabaseFixture database, Guid sessionId)
        : DbCommandInterceptor
    {
        public bool Revoked { get; private set; }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!Revoked && command.CommandText.Contains("UltimaAtividadeEmUtc", StringComparison.Ordinal))
            {
                await SecurityDatabase.ExecuteAsync(database,
                    $"UPDATE \"SessoesAutenticacao\" SET \"RevogadaEmUtc\" = \"CriadaEmUtc\" WHERE \"Id\" = '{sessionId}';");
                Revoked = true;
            }

            return result;
        }
    }

    /// <summary>Incrementa a revisão em outra conexão antes do SaveChanges da renovação.</summary>
    private sealed class ConcurrentRevisionInterceptor(IPostgreSqlDatabaseFixture database, Guid sessionId)
        : SaveChangesInterceptor
    {
        public bool Applied { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!Applied)
            {
                await SecurityDatabase.ExecuteAsync(database,
                    $"UPDATE \"SessoesAutenticacao\" SET \"Revisao\" = \"Revisao\" + 1 WHERE \"Id\" = '{sessionId}';");
                Applied = true;
            }

            return result;
        }
    }
}
