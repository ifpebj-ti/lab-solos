using LabSolos_Server_DotNet8.DTOs.Auth;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tests.Infrastructure;

namespace Tests.Security;

[Collection(SecurityPostgreSqlGroup.Name)]
public sealed class PasswordChangeRateLimitServiceBranchTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    private static int _nextAccountId = 610_000;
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
    public void ConstructorRejectsMissingDependencies()
    {
        using var context = SecurityDatabase.CreateUnreachableContext();
        var credentials = Mock.Of<ICredentialService>();
        var throttle = SecurityScenario.Throttle(context, _clock);
        var telemetry = Telemetry();

        Assert.Throws<ArgumentNullException>(() => new PasswordChangeRateLimitService(null!, throttle, _keyFactory, telemetry));
        Assert.Throws<ArgumentNullException>(() => new PasswordChangeRateLimitService(credentials, null!, _keyFactory, telemetry));
        Assert.Throws<ArgumentNullException>(() => new PasswordChangeRateLimitService(credentials, throttle, null!, telemetry));
        Assert.Throws<ArgumentNullException>(() => new PasswordChangeRateLimitService(credentials, throttle, _keyFactory, null!));
        Assert.Throws<ArgumentNullException>(() => PasswordChangeRateLimitPolicy.CreateRule(1, null!));
    }

    [Fact]
    public async Task RejectsAMissingRequestBeforeAdmission()
    {
        await using var context = SecurityDatabase.CreateUnreachableContext();
        var service = CreateService(context, Mock.Of<ICredentialService>());

        await Assert.ThrowsAsync<ArgumentNullException>(() => service.ChangePasswordAsync(1, null!));
    }

    [Fact]
    public async Task UnreachableLimiterReturnsUnavailableWithoutCallingTheCredentialService()
    {
        await using var context = SecurityDatabase.CreateUnreachableContext();
        var credentials = new Mock<ICredentialService>(MockBehavior.Strict);
        var service = CreateService(context, credentials.Object);

        var result = await service.ChangePasswordAsync(NextAccountId(), Request());

        Assert.Equal(CredentialChangeStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task OnlyInvalidCurrentPasswordsConsumeTheFailureQuota()
    {
        var accountId = NextAccountId();
        var credentials = new Mock<ICredentialService>();
        credentials.SetupSequence(service => service.ChangePasswordAsync(
                accountId, It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CredentialChangeResult.ValidationFailed("password_common"))
            .ReturnsAsync(CredentialChangeResult.Success())
            .ReturnsAsync(CredentialChangeResult.ValidationFailed(CredentialErrorCodes.CurrentPasswordInvalid))
            .ReturnsAsync(CredentialChangeResult.ValidationFailed(CredentialErrorCodes.CurrentPasswordInvalid))
            .ReturnsAsync(CredentialChangeResult.ValidationFailed(CredentialErrorCodes.CurrentPasswordInvalid))
            .ReturnsAsync(CredentialChangeResult.ValidationFailed(CredentialErrorCodes.CurrentPasswordInvalid))
            .ReturnsAsync(CredentialChangeResult.ValidationFailed(CredentialErrorCodes.CurrentPasswordInvalid));

        var results = new List<CredentialChangeResult>();
        for (var attempt = 0; attempt < 8; attempt++)
        {
            await using var context = SecurityDatabase.CreateContext(database);
            results.Add(await CreateService(context, credentials.Object).ChangePasswordAsync(accountId, Request()));
        }

        Assert.Equal("password_common", results[0].Code);
        Assert.Equal(CredentialChangeStatus.Success, results[1].Status);
        Assert.All(results.Skip(2).Take(5), result => Assert.Equal(CredentialErrorCodes.CurrentPasswordInvalid, result.Code));
        Assert.Equal(CredentialChangeStatus.RateLimited, results[7].Status);
        Assert.True(results[7].RetryAfterSeconds > 0);
    }

    [Fact]
    public async Task FullLimiterCapacityIsReportedAsRateLimited()
    {
        var options = new AuthenticationProtectionOptions { MaxBucketsPerScope = 1 };
        var credentials = new Mock<ICredentialService>();
        credentials.Setup(service => service.ChangePasswordAsync(
                It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CredentialChangeResult.ValidationFailed(CredentialErrorCodes.CurrentPasswordInvalid));

        await using (var first = SecurityDatabase.CreateContext(database))
        {
            await CreateService(first, credentials.Object, options).ChangePasswordAsync(NextAccountId(), Request());
        }

        await using var second = SecurityDatabase.CreateContext(database);
        var result = await CreateService(second, credentials.Object, options).ChangePasswordAsync(NextAccountId(), Request());

        Assert.Equal(CredentialChangeStatus.RateLimited, result.Status);
        Assert.Equal(30, result.RetryAfterSeconds);
    }

    public static TheoryData<string> InfrastructureFailures => new()
    {
        "database",
        "io",
        "access",
        "timeout",
        "crypto",
        "internal-cancel",
        "wrapped-timeout"
    };

    [Theory]
    [MemberData(nameof(InfrastructureFailures))]
    public async Task DependencyFailuresDuringTheChangeReturnUnavailable(string failure)
    {
        var credentials = new Mock<ICredentialService>();
        credentials.Setup(service => service.ChangePasswordAsync(
                It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(SecurityScenario.InfrastructureFailure(failure));
        await using var context = SecurityDatabase.CreateContext(database);

        var result = await CreateService(context, credentials.Object).ChangePasswordAsync(NextAccountId(), Request());

        Assert.Equal(CredentialChangeStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task UnexpectedFailuresAreNotConvertedToUnavailable()
    {
        var credentials = new Mock<ICredentialService>();
        credentials.Setup(service => service.ChangePasswordAsync(
                It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("synthetic programming error"));
        await using var context = SecurityDatabase.CreateContext(database);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateService(context, credentials.Object).ChangePasswordAsync(NextAccountId(), Request()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CallerCancellationDuringTheChangeIsPropagated(bool wrapped)
    {
        using var cancellation = new CancellationTokenSource();
        var credentials = new Mock<ICredentialService>();
        credentials.Setup(service => service.ChangePasswordAsync(
                It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromException<CredentialChangeResult>(
                SecurityScenario.CallerCancellation(cancellation, wrapped)));
        await using var context = SecurityDatabase.CreateContext(database);
        var service = CreateService(context, credentials.Object);

        var exception = await Assert.ThrowsAnyAsync<Exception>(
            () => service.ChangePasswordAsync(NextAccountId(), Request(), cancellation.Token));

        Assert.IsType(SecurityScenario.CallerCancellationType(wrapped), exception);
    }

    private PasswordChangeRateLimitService CreateService(
        LabSolos_Server_DotNet8.Data.Context.AppDbContext context,
        ICredentialService credentials,
        AuthenticationProtectionOptions? options = null) =>
        new(credentials, SecurityScenario.Throttle(context, _clock, options), _keyFactory, Telemetry());

    private static AuthenticationProtectionTelemetry Telemetry() =>
        new(NullLogger<AuthenticationProtectionTelemetry>.Instance);

    private static ChangePasswordDTO Request() => new()
    {
        CurrentPassword = "synthetic-current",
        NewPassword = "synthetic-new-password",
        Confirmation = "synthetic-new-password"
    };

    private static int NextAccountId() => Interlocked.Increment(ref _nextAccountId);
}
