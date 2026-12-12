using System.Data.Common;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Tests.Infrastructure;

namespace Tests.Security;

[Collection(SecurityPostgreSqlGroup.Name)]
public sealed class CredentialServiceBranchTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    private const string Token = "synthetic-reset-token";
    private readonly ControlledTimeProvider _clock = new(SecurityScenario.Instant);
    private readonly ThrottleKeyFactory _keyFactory = SecurityScenario.KeyFactory();

    public async Task InitializeAsync()
    {
        await SecurityDatabase.EnsureMigratedAsync(database);
        await SecurityDatabase.ResetThrottleStateAsync(database);
    }

    public Task DisposeAsync()
    {
        _keyFactory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task RelationalPasswordChangeRollsBackRejectedCurrentPassword()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        await using var context = SecurityDatabase.CreateContext(database);
        var sut = CreateService(context, Hasher(PasswordVerificationResult.Failed));

        var result = await sut.ChangePasswordAsync(user.Id, "wrong-password", "new-password", "new-password");

        Assert.Equal(CredentialErrorCodes.CurrentPasswordInvalid, result.Code);
        Assert.Null(context.Database.CurrentTransaction);
        await AssertCredentialUnchangedAsync(user.Id);
    }

    [Fact]
    public async Task RelationalPasswordChangeRollsBackAConcurrentSessionVersionChange()
    {
        var user = await SecurityDatabase.AddUserAsync(database);
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(database.ConnectionString)
            .AddInterceptors(new ConcurrentSessionVersionInterceptor(database, user.Id))
            .Options);
        var sut = CreateService(context, Hasher(PasswordVerificationResult.Success));

        var result = await sut.ChangePasswordAsync(user.Id, "current-password", "new-password", "new-password");

        Assert.Equal(CredentialChangeStatus.Conflict, result.Status);
        Assert.Empty(context.ChangeTracker.Entries());
        var stored = await SecurityDatabase.ScalarAsync(database,
            $"SELECT \"SenhaHash\" FROM \"Usuarios\" WHERE \"Id\" = {user.Id};");
        Assert.Equal("old-hash", stored);
    }

    [Fact]
    public async Task RelationalResetWithoutThrottleServicesFailsClosed()
    {
        await using var context = SecurityDatabase.CreateUnreachableContext();
        var sut = CreateService(context, Hasher(PasswordVerificationResult.Success));

        var result = await sut.ResetPasswordAsync("user@example.test", Token, "new-password", "new-password");

        Assert.Equal(CredentialChangeStatus.Unavailable, result.Status);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("throttle-only")]
    [InlineData("without-options")]
    [InlineData("without-recovery-code")]
    public async Task ResetFailsClosedWhenAnyThrottleDependencyIsMissing(string registration)
    {
        await using var throttleContext = SecurityDatabase.CreateContext(database);
        var services = new ServiceCollection();
        if (registration != "none")
        {
            services.AddSingleton(SecurityScenario.Throttle(throttleContext, _clock));
        }

        if (registration is "without-options" or "without-recovery-code")
        {
            services.AddSingleton(_keyFactory);
        }

        if (registration == "without-recovery-code")
        {
            services.AddSingleton(Options.Create(new AuthenticationProtectionOptions { RecoveryCode = null! }));
        }

        await using var provider = services.BuildServiceProvider();
        await using var context = SecurityDatabase.CreateContext(database);
        var sut = CreateService(context, Hasher(PasswordVerificationResult.Success), provider);

        var result = await sut.ResetPasswordAsync("user@example.test", Token, "new-password", "new-password");

        Assert.Equal(CredentialChangeStatus.Unavailable, result.Status);
    }

    [Theory]
    [InlineData("password_common", "password_common")]
    [InlineData(null, "password_invalid")]
    public async Task ThrottledResetReportsPolicyRejectionAsAFailure(string? policyCode, string expectedCode)
    {
        var user = await AddResettableUserAsync();
        var policy = new Mock<IPasswordPolicy>();
        policy.Setup(candidate => candidate.Validate(It.IsAny<string?>()))
            .Returns(new PasswordPolicyResult(false, policyCode));
        await using var harness = CreateThrottledHarness();
        var sut = CreateService(harness.Context, Hasher(PasswordVerificationResult.Success), harness.Provider, policy.Object);

        var result = await sut.ResetPasswordAsync(user.Email, Token, "blocked-password", "blocked-password");

        Assert.Equal(expectedCode, result.Code);
        await AssertCredentialUnchangedAsync(user.Id);
    }

    [Fact]
    public async Task ThrottledResetSucceedsWithoutAnOptionalRecoveryJobRepository()
    {
        var user = await AddResettableUserAsync();
        await using var harness = CreateThrottledHarness();
        var sut = CreateService(harness.Context, Hasher(PasswordVerificationResult.Success), harness.Provider);

        var result = await sut.ResetPasswordAsync(user.Email, Token, "new-password", "new-password");

        Assert.Equal(CredentialChangeStatus.Success, result.Status);
        var stored = await SecurityDatabase.ScalarAsync(database,
            $"SELECT \"SenhaHash\" FROM \"Usuarios\" WHERE \"Id\" = {user.Id};");
        Assert.Equal("new-hash", stored);
    }

    [Fact]
    public async Task LegacyResetWithoutTokenIsRejected()
    {
        await AddResettableUserAsync();
        await using var harness = CreateThrottledHarness();
        var sut = CreateService(harness.Context, Hasher(PasswordVerificationResult.Success), harness.Provider);

        var result = await sut.ResetPasswordAsync(null, null, "new-password", "new-password", allowLegacyTokenOnly: true);

        Assert.Equal(CredentialErrorCodes.PasswordResetInvalid, result.Code);
    }

    [Fact]
    public async Task RepeatedResetFailuresAreRateLimited()
    {
        var user = await AddResettableUserAsync();
        var options = new AuthenticationProtectionOptions
        {
            RecoveryCode = new RecoveryCodeThrottleOptions { RecipientFailures = 1, IpFailures = 30, WindowSeconds = 900 }
        };
        await using var harness = CreateThrottledHarness(options);
        var sut = CreateService(harness.Context, Hasher(PasswordVerificationResult.Success), harness.Provider);

        var first = await sut.ResetPasswordAsync(user.Email, "wrong-token", "new-password", "new-password");
        var second = await sut.ResetPasswordAsync(user.Email, Token, "new-password", "new-password");

        Assert.Equal(CredentialErrorCodes.PasswordResetInvalid, first.Code);
        Assert.Equal(CredentialChangeStatus.RateLimited, second.Status);
        Assert.True(second.RetryAfterSeconds > 0);
    }

    [Fact]
    public async Task FullRecoveryCodeCapacityIsReportedAsRateLimited()
    {
        var first = await AddResettableUserAsync();
        var second = await AddResettableUserAsync();
        var options = new AuthenticationProtectionOptions { MaxBucketsPerScope = 1 };
        await using var harness = CreateThrottledHarness(options);
        var sut = CreateService(harness.Context, Hasher(PasswordVerificationResult.Success), harness.Provider);

        var allowed = await sut.ResetPasswordAsync(first.Email, "wrong-token", "new-password", "new-password");
        var exhausted = await sut.ResetPasswordAsync(second.Email, Token, "new-password", "new-password");

        Assert.Equal(CredentialErrorCodes.PasswordResetInvalid, allowed.Code);
        Assert.Equal(CredentialChangeStatus.RateLimited, exhausted.Status);
        Assert.Equal(30, exhausted.RetryAfterSeconds);
    }

    [Fact]
    public async Task UnreachableLimiterMakesTheResetUnavailable()
    {
        var user = await AddResettableUserAsync();
        await using var throttleContext = SecurityDatabase.CreateUnreachableContext();
        await using var provider = ThrottleServices(throttleContext, new AuthenticationProtectionOptions());
        await using var context = SecurityDatabase.CreateContext(database);
        var sut = CreateService(context, Hasher(PasswordVerificationResult.Success), provider);

        var result = await sut.ResetPasswordAsync(user.Email, Token, "new-password", "new-password");

        Assert.Equal(CredentialChangeStatus.Unavailable, result.Status);
    }

    public static TheoryData<string, bool> InfrastructureLookupFailures => new()
    {
        { "database", false },
        { "timeout", true },
        { "internal-cancel", false },
        { "wrapped-timeout", true }
    };

    [Theory]
    [MemberData(nameof(InfrastructureLookupFailures))]
    public async Task InfrastructureFailureWhileResolvingTheResetIsUnavailable(string failure, bool legacyTokenOnly)
    {
        var user = await AddResettableUserAsync();
        await using var harness = CreateThrottledHarness(failure: () => SecurityScenario.InfrastructureFailure(failure));

        var result = await CreateService(harness.Context, Hasher(PasswordVerificationResult.Success), harness.Provider)
            .ResetPasswordAsync(
                legacyTokenOnly ? null : user.Email,
                Token,
                "new-password",
                "new-password",
                allowLegacyTokenOnly: legacyTokenOnly);

        Assert.Equal(CredentialChangeStatus.Unavailable, result.Status);
        await AssertCredentialUnchangedAsync(user.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnexpectedFailureWhileResolvingTheResetIsPropagated(bool legacyTokenOnly)
    {
        var user = await AddResettableUserAsync();
        await using var harness = CreateThrottledHarness(
            failure: () => new InvalidOperationException("synthetic programming error"));
        var sut = CreateService(harness.Context, Hasher(PasswordVerificationResult.Success), harness.Provider);

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.ResetPasswordAsync(
            legacyTokenOnly ? null : user.Email,
            Token,
            "new-password",
            "new-password",
            allowLegacyTokenOnly: legacyTokenOnly));
    }

    [Fact]
    public async Task UnexpectedFailureWhileApplyingTheResetIsPropagatedWithoutChangingTheCredential()
    {
        var user = await AddResettableUserAsync();
        await using var harness = CreateThrottledHarness();
        var hasher = new Mock<IPasswordHasher<Usuario>>();
        hasher.Setup(candidate => candidate.HashPassword(It.IsAny<Usuario>(), It.IsAny<string>()))
            .Throws(new InvalidOperationException("synthetic hasher defect"));
        var sut = CreateService(harness.Context, hasher.Object, harness.Provider);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.ResetPasswordAsync(user.Email, Token, "new-password", "new-password"));

        await AssertCredentialUnchangedAsync(user.Id);
    }

    [Fact]
    public async Task InfrastructureFailureWhileApplyingTheResetIsUnavailableWithoutChangingTheCredential()
    {
        var user = await AddResettableUserAsync();
        await using var harness = CreateThrottledHarness();
        var hasher = new Mock<IPasswordHasher<Usuario>>();
        hasher.Setup(candidate => candidate.HashPassword(It.IsAny<Usuario>(), It.IsAny<string>()))
            .Throws(SecurityScenario.InfrastructureFailure("timeout"));
        var sut = CreateService(harness.Context, hasher.Object, harness.Provider);

        var result = await sut.ResetPasswordAsync(user.Email, Token, "new-password", "new-password");

        Assert.Equal(CredentialChangeStatus.Unavailable, result.Status);
        await AssertCredentialUnchangedAsync(user.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CallerCancellationWhileResolvingTheResetIsPropagated(bool wrapped)
    {
        var user = await AddResettableUserAsync();
        using var cancellation = new CancellationTokenSource();
        await using var harness = CreateThrottledHarness(
            failure: () => SecurityScenario.CallerCancellation(cancellation, wrapped));
        var sut = CreateService(harness.Context, Hasher(PasswordVerificationResult.Success), harness.Provider);

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => sut.ResetPasswordAsync(
            user.Email, Token, "new-password", "new-password", cancellationToken: cancellation.Token));

        Assert.IsType(SecurityScenario.CallerCancellationType(wrapped), exception);
    }

    private async Task<Usuario> AddResettableUserAsync() =>
        await SecurityDatabase.AddUserAsync(database, user =>
        {
            user.TokenRedefinicaoHash = SecurityScenario.HashResetToken(Token);
            user.TokenExpiracao = SecurityScenario.Instant.AddMinutes(1).UtcDateTime;
        });

    private async Task AssertCredentialUnchangedAsync(int userId)
    {
        var stored = await SecurityDatabase.ScalarAsync(database,
            $"SELECT \"SenhaHash\" || ':' || \"VersaoSessao\" FROM \"Usuarios\" WHERE \"Id\" = {userId};");
        Assert.Equal("old-hash:7", stored);
    }

    private ThrottledHarness CreateThrottledHarness(
        AuthenticationProtectionOptions? options = null,
        Func<Exception>? failure = null)
    {
        var throttleContext = SecurityDatabase.CreateContext(database);
        var provider = ThrottleServices(throttleContext, options ?? new AuthenticationProtectionOptions());
        var builder = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString);
        if (failure is not null)
        {
            builder.AddInterceptors(new FailingUserQueryInterceptor(failure));
        }

        return new ThrottledHarness(new AppDbContext(builder.Options), throttleContext, provider);
    }

    private ServiceProvider ThrottleServices(AppDbContext throttleContext, AuthenticationProtectionOptions options)
    {
        var services = new ServiceCollection();
        services.AddSingleton(SecurityScenario.Throttle(throttleContext, _clock, options));
        services.AddSingleton(_keyFactory);
        services.AddSingleton(Options.Create(options));
        return services.BuildServiceProvider();
    }

    private CredentialService CreateService(
        AppDbContext context,
        IPasswordHasher<Usuario> hasher,
        IServiceProvider? provider = null,
        IPasswordPolicy? policy = null)
    {
        var acceptingPolicy = new Mock<IPasswordPolicy>();
        acceptingPolicy.Setup(candidate => candidate.Validate(It.IsAny<string?>())).Returns(PasswordPolicyResult.Valid);
        return new CredentialService(
            context,
            policy ?? acceptingPolicy.Object,
            hasher,
            new CredentialTelemetry(NullLogger<CredentialTelemetry>.Instance),
            _clock,
            provider);
    }

    private static IPasswordHasher<Usuario> Hasher(PasswordVerificationResult verification)
    {
        var hasher = new Mock<IPasswordHasher<Usuario>>();
        hasher.Setup(candidate => candidate.VerifyHashedPassword(It.IsAny<Usuario>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(verification);
        hasher.Setup(candidate => candidate.HashPassword(It.IsAny<Usuario>(), It.IsAny<string>())).Returns("new-hash");
        return hasher.Object;
    }

    private sealed class ThrottledHarness(AppDbContext context, AppDbContext throttleContext, ServiceProvider provider)
        : IAsyncDisposable
    {
        public AppDbContext Context { get; } = context;

        public ServiceProvider Provider { get; } = provider;

        public async ValueTask DisposeAsync()
        {
            await Provider.DisposeAsync();
            await Context.DisposeAsync();
            await throttleContext.DisposeAsync();
        }
    }

    /// <summary>Falha as consultas de usuário do serviço de credenciais sem afetar o limitador.</summary>
    private sealed class FailingUserQueryInterceptor(Func<Exception> failure) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default) =>
            command.CommandText.Contains("\"Usuarios\"", StringComparison.Ordinal)
                ? throw failure()
                : ValueTask.FromResult(result);
    }

    /// <summary>Incrementa a versão de sessão em outra conexão antes do SaveChanges da troca de senha.</summary>
    private sealed class ConcurrentSessionVersionInterceptor(IPostgreSqlDatabaseFixture database, int userId)
        : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            await SecurityDatabase.ExecuteAsync(database,
                $"UPDATE \"Usuarios\" SET \"VersaoSessao\" = \"VersaoSessao\" + 1 WHERE \"Id\" = {userId};");
            return result;
        }
    }
}
