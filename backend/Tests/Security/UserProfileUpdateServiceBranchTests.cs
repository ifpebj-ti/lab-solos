using System.Security.Claims;
using AutoMapper;
using Core.DTOs.Mappings;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.DTOs.Usuarios;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.JsonPatch;
using Microsoft.AspNetCore.JsonPatch.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using Tests.Infrastructure;

namespace Tests.Security;

[Collection(SecurityPostgreSqlGroup.Name)]
public sealed class UserProfileUpdateServiceBranchTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    private const string FormerAddressReserved = "The former email address is reserved by another account.";
    private static readonly IMapper Mapper = new MapperConfiguration(
        configuration => configuration.AddProfile<UsuarioMappingProfile>(),
        NullLoggerFactory.Instance).CreateMapper();

    private readonly ControlledTimeProvider _clock = new(SecurityScenario.Instant);
    private readonly ThrottleKeyFactory _keyFactory = SecurityScenario.KeyFactory();

    public Task InitializeAsync() => SecurityDatabase.EnsureMigratedAsync(database);

    public Task DisposeAsync()
    {
        _keyFactory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public void ConstructorRejectsMissingDependencies()
    {
        using var context = SecurityDatabase.CreateUnreachableContext();
        var hasher = Mock.Of<IPasswordHasher<Usuario>>();
        var guard = new AdminContinuityGuard(context);

        Assert.Throws<ArgumentNullException>(() => new UserProfileUpdateService(null!, Mapper, hasher, guard));
        Assert.Throws<ArgumentNullException>(() => new UserProfileUpdateService(context, null!, hasher, guard));
        Assert.Throws<ArgumentNullException>(() => new UserProfileUpdateService(context, Mapper, null!, guard));
        Assert.Throws<ArgumentNullException>(() => new UserProfileUpdateService(context, Mapper, hasher, null!));
    }

    [Fact]
    public async Task AdministratorWhoseOwnAccountIsMissingIsForbidden()
    {
        var target = await SecurityDatabase.AddUserAsync(database);
        await using var context = SecurityDatabase.CreateContext(database);

        var result = await CreateService(context).UpdateAsync(
            target.Id,
            Principal(NivelUsuario.Administrador, (ClaimTypes.NameIdentifier, "2147483000")),
            NamePatch());

        Assert.Equal(UserProfileUpdateStatus.Forbidden, result.Status);
    }

    public static TheoryData<string> UnusableCallerIdentities => new()
    {
        "no-identity",
        "unauthenticated",
        "conflicting-subjects",
        "non-numeric",
        "zero"
    };

    [Theory]
    [MemberData(nameof(UnusableCallerIdentities))]
    public async Task OwnersWithoutAUsableSubjectCannotSeeTheAccount(string identity)
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var principal = identity switch
        {
            "no-identity" => new ClaimsPrincipal(),
            "unauthenticated" => new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))])),
            "conflicting-subjects" => Principal(NivelUsuario.Comum,
                (ClaimTypes.NameIdentifier, user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("sub", "999")),
            "non-numeric" => Principal(NivelUsuario.Comum, (ClaimTypes.NameIdentifier, "abc")),
            _ => Principal(NivelUsuario.Comum, (ClaimTypes.NameIdentifier, "0"))
        };
        await using var context = SecurityDatabase.CreateContext(database);

        var result = await CreateService(context).UpdateAsync(user.Id, principal, NamePatch());

        Assert.Equal(UserProfileUpdateStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task OwnerIdentifiedByTheSubClaimCanUpdateTheProfile()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        await using var context = SecurityDatabase.CreateContext(database);

        var result = await CreateService(context).UpdateAsync(
            user.Id,
            Principal(NivelUsuario.Comum, ("sub", user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            NamePatch());

        Assert.Equal(UserProfileUpdateStatus.Updated, result.Status);
        Assert.Equal("Updated Synthetic Name", result.UpdatedUser!.NomeCompleto);
    }

    [Fact]
    public async Task AdministratorWithoutASubjectCannotConfirmAnEmailChange()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        await using var context = SecurityDatabase.CreateContext(database);
        var result = await CreateService(context).UpdateAsync(user.Id, Principal(NivelUsuario.Administrador), EmailChangePatch());

        Assert.Equal(UserProfileUpdateStatus.Invalid, result.Status);
        Assert.Contains("senhaAtual", result.Errors!.Keys);
    }

    [Fact]
    public async Task EmailLongerThanTheProtocolLimitIsInvalid()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        await using var context = SecurityDatabase.CreateContext(database);
        var patch = Patch(("/email", new string('a', 250) + "@example.test"));

        var result = await CreateService(context).UpdateAsync(user.Id, Owner(user), patch);

        Assert.Equal(UserProfileUpdateStatus.Invalid, result.Status);
        Assert.Contains("email", result.Errors!.Keys);
    }

    public static TheoryData<string, UserProfileUpdateStatus> PersistenceFailures => new()
    {
        { "IX_Usuarios_Email", UserProfileUpdateStatus.Conflict },
        { "PK_EmailAddressReservations", UserProfileUpdateStatus.Conflict },
        { "UX_EmailChangeNoticeJobs_Operation_Recipient", UserProfileUpdateStatus.Conflict },
        { "IX_Other_Unique", UserProfileUpdateStatus.Unavailable },
        { "foreign-key", UserProfileUpdateStatus.Unavailable },
        { "without-postgres-detail", UserProfileUpdateStatus.Unavailable },
        { "concurrency", UserProfileUpdateStatus.Conflict },
        { "former-address", UserProfileUpdateStatus.Conflict }
    };

    [Theory]
    [MemberData(nameof(PersistenceFailures))]
    public async Task PersistenceFailuresAreMappedToStableOutcomes(string failure, UserProfileUpdateStatus expected)
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        await using var context = FailingContext(() => failure switch
        {
            "foreign-key" => new DbUpdateException("synthetic", Postgres(PostgresErrorCodes.ForeignKeyViolation, "IX_Usuarios_Email")),
            "without-postgres-detail" => new DbUpdateException("synthetic", new InvalidOperationException("inner")),
            "concurrency" => new DbUpdateConcurrencyException("synthetic concurrency conflict"),
            "former-address" => new InvalidOperationException(FormerAddressReserved),
            _ => new DbUpdateException("synthetic", Postgres(PostgresErrorCodes.UniqueViolation, failure))
        });

        var result = await CreateService(context).UpdateAsync(user.Id, Owner(user), NamePatch());

        Assert.Equal(expected, result.Status);
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Equal("Synthetic Security User", await SecurityDatabase.ScalarAsync(database,
            $"SELECT \"NomeCompleto\" FROM \"Usuarios\" WHERE \"Id\" = {user.Id};"));
    }

    [Fact]
    public async Task UnexpectedInvalidOperationsArePropagated()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        await using var context = FailingContext(() => new InvalidOperationException("synthetic programming error"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateService(context).UpdateAsync(user.Id, Owner(user), NamePatch()));
    }

    [Fact]
    public async Task EmailChangeFailsWhenTheRecoveryQueueCapacityIsInconsistent()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        var jobId = await AddPendingRecoveryJobAsync(user);
        await SecurityDatabase.ExecuteAsync(database,
            $"UPDATE \"AuthenticationProtectionCapacity\" SET \"Allocated\" = 0 WHERE \"Scope\" = '{AuthenticationProtectionCapacity.RecoveryJobs}';");
        try
        {
            await using var context = SecurityDatabase.CreateContext(database);

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => CreateEmailChangeService(context).UpdateAsync(user.Id, Owner(user), EmailChangePatch()));

            Assert.Contains("inconsistent", exception.Message, StringComparison.Ordinal);
            Assert.Equal("Pending", await SecurityDatabase.ScalarAsync(database,
                $"SELECT \"Status\" FROM \"PasswordRecoveryJobs\" WHERE \"Id\" = '{jobId}';"));
        }
        finally
        {
            await SecurityDatabase.ExecuteAsync(database, $"DELETE FROM \"PasswordRecoveryJobs\" WHERE \"Id\" = '{jobId}';");
        }
    }

    [Fact]
    public async Task EmailChangeFailsWhenTheRecoveryQueueCapacityIsMissing()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        await SecurityDatabase.ExecuteAsync(database,
            $"DELETE FROM \"AuthenticationProtectionCapacity\" WHERE \"Scope\" = '{AuthenticationProtectionCapacity.RecoveryJobs}';");
        try
        {
            await using var context = SecurityDatabase.CreateContext(database);

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => CreateEmailChangeService(context).UpdateAsync(user.Id, Owner(user), EmailChangePatch()));

            Assert.Contains("not initialized", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            await SecurityDatabase.ExecuteAsync(database,
                $"INSERT INTO \"AuthenticationProtectionCapacity\" (\"Scope\", \"Allocated\") VALUES ('{AuthenticationProtectionCapacity.RecoveryJobs}', 0) ON CONFLICT DO NOTHING;");
        }
    }

    private static UserProfileUpdateService CreateService(AppDbContext context) =>
        new(context, Mapper, Hasher(), new AdminContinuityGuard(context));

    private UserProfileUpdateService CreateEmailChangeService(AppDbContext context) =>
        new(
            context,
            Mapper,
            Hasher(),
            new AdminContinuityGuard(context),
            _keyFactory,
            new EmailAddressReservationService(context, _keyFactory, new RecoveryPayloadProtector(new SingleKeyProvider()), _clock),
            Mock.Of<IAuditoriaService>());

    private async Task<Guid> AddPendingRecoveryJobAsync(Usuario user)
    {
        var job = new PasswordRecoveryJob
        {
            Id = Guid.NewGuid(),
            DeliveryKeyHash = _keyFactory.CreateRecoveryDeliveryKey(user.Email),
            RecipientKeyHash = new byte[32],
            PayloadCiphertext = [1, 2, 3],
            PayloadNonce = new byte[12],
            PayloadTag = new byte[16],
            EncryptionKeyId = SingleKeyProvider.KeyId,
            CreatedAt = SecurityScenario.Instant,
            ExpiresAt = SecurityScenario.Instant.AddMinutes(15),
            NextAttemptAt = SecurityScenario.Instant,
            Status = PasswordRecoveryJobStatus.Pending,
            UserId = user.Id,
            SessionVersion = user.VersaoSessao
        };
        await using var context = SecurityDatabase.CreateContext(database);
        context.PasswordRecoveryJobs.Add(job);
        await context.SaveChangesAsync();
        return job.Id;
    }

    private AppDbContext FailingContext(Func<Exception> failure) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(database.ConnectionString)
            .AddInterceptors(new FailingSaveInterceptor(failure))
            .Options);

    private static PostgresException Postgres(string sqlState, string constraint) =>
        new("synthetic", "ERROR", "ERROR", sqlState, constraintName: constraint);

    private static IPasswordHasher<Usuario> Hasher()
    {
        var hasher = new Mock<IPasswordHasher<Usuario>>();
        hasher.Setup(candidate => candidate.VerifyHashedPassword(It.IsAny<Usuario>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(PasswordVerificationResult.Success);
        return hasher.Object;
    }

    private static JsonPatchDocument<UsuarioDTOPatchRequest> NamePatch() =>
        Patch(("/nomeCompleto", "Updated Synthetic Name"));

    private static JsonPatchDocument<UsuarioDTOPatchRequest> EmailChangePatch() =>
        Patch(("/email", $"changed-{Guid.NewGuid():N}@example.test"), ("/senhaAtual", "current-password"));

    private static JsonPatchDocument<UsuarioDTOPatchRequest> Patch(params (string Path, string Value)[] replacements)
    {
        var patch = new JsonPatchDocument<UsuarioDTOPatchRequest>();
        foreach (var (path, value) in replacements)
        {
            patch.Operations.Add(new Operation<UsuarioDTOPatchRequest>("replace", path, null, value));
        }

        return patch;
    }

    private static ClaimsPrincipal Owner(Usuario user) =>
        Principal(NivelUsuario.Comum, (ClaimTypes.NameIdentifier, user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    private static ClaimsPrincipal Principal(NivelUsuario role, params (string Type, string Value)[] claims)
    {
        var identityClaims = claims.Select(claim => new Claim(claim.Type, claim.Value)).ToList();
        identityClaims.Add(new Claim(ClaimTypes.Role, role.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(identityClaims, "synthetic"));
    }

    private sealed class FailingSaveInterceptor(Func<Exception> failure) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default) =>
            throw failure();
    }

    private sealed class SingleKeyProvider : IRecoveryEncryptionKeyProvider
    {
        public const string KeyId = "synthetic-active";

        public string ActiveKeyId => KeyId;

        public byte[] CopyKey(string keyId) => Enumerable.Repeat((byte)7, 32).ToArray();
    }
}
