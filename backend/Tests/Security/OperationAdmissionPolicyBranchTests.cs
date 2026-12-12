using System.Net;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Infrastructure;

namespace Tests.Security;

[Collection(SecurityPostgreSqlGroup.Name)]
public sealed class OperationAdmissionPolicyBranchTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    private static int _nextAccountId = 620_000;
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
        var throttle = SecurityScenario.Throttle(context, _clock);
        var logger = NullLogger<OperationAdmissionPolicy>.Instance;

        Assert.Throws<ArgumentNullException>(() => new OperationAdmissionPolicy(null!, _keyFactory, logger));
        Assert.Throws<ArgumentNullException>(() => new OperationAdmissionPolicy(throttle, null!, logger));
        Assert.Throws<ArgumentNullException>(() => new OperationAdmissionPolicy(throttle, _keyFactory, null!));
    }

    [Fact]
    public async Task EveryOperationIsAdmittedWhileItsQuotaIsAvailable()
    {
        var accountId = NextAccountId();
        await using var context = SecurityDatabase.CreateContext(database);
        var policy = CreatePolicy(context);

        Assert.Equal(OperationAdmissionStatus.Allowed, (await policy.AdmitPublicRegistrationAsync(IPAddress.Parse("198.51.100.7"))).Status);
        Assert.Equal(OperationAdmissionStatus.Allowed, (await policy.AdmitLoanCreationAsync(accountId)).Status);
        Assert.Equal(OperationAdmissionStatus.Allowed, (await policy.AdmitAuditQueryAsync(accountId)).Status);
        Assert.Equal(OperationAdmissionStatus.Allowed, (await policy.AdmitAuditExportAsync(accountId)).Status);
    }

    [Fact]
    public async Task ExhaustedQuotaIsRateLimitedWithARetryDelay()
    {
        var administratorId = NextAccountId();
        var results = new List<OperationAdmissionResult>();
        for (var attempt = 0; attempt <= OperationAdmissionPolicy.AuditExportLimit; attempt++)
        {
            await using var context = SecurityDatabase.CreateContext(database);
            results.Add(await CreatePolicy(context).AdmitAuditExportAsync(administratorId));
        }

        Assert.All(results.Take(OperationAdmissionPolicy.AuditExportLimit),
            result => Assert.Equal(OperationAdmissionStatus.Allowed, result.Status));
        var limited = results[^1];
        Assert.Equal(OperationAdmissionStatus.RateLimited, limited.Status);
        Assert.True(limited.RetryAfterSeconds >= 1);
    }

    [Fact]
    public async Task FullLimiterCapacityIsReportedAsRateLimited()
    {
        var options = new AuthenticationProtectionOptions { MaxBucketsPerScope = 1 };
        await using (var first = SecurityDatabase.CreateContext(database))
        {
            Assert.Equal(OperationAdmissionStatus.Allowed,
                (await CreatePolicy(first, options).AdmitLoanCreationAsync(NextAccountId())).Status);
        }

        await using var second = SecurityDatabase.CreateContext(database);
        var result = await CreatePolicy(second, options).AdmitLoanCreationAsync(NextAccountId());

        Assert.Equal(OperationAdmissionStatus.RateLimited, result.Status);
        Assert.Equal(30, result.RetryAfterSeconds);
    }

    [Fact]
    public async Task UnreachableLimiterIsReportedAsUnavailable()
    {
        await using var context = SecurityDatabase.CreateUnreachableContext();

        var result = await CreatePolicy(context).AdmitAuditQueryAsync(NextAccountId());

        Assert.Equal(OperationAdmissionStatus.Unavailable, result.Status);
    }

    public static TheoryData<string> CompletionFailures => new()
    {
        "database",
        "timeout",
        "internal-cancel",
        "wrapped-database"
    };

    [Theory]
    [MemberData(nameof(CompletionFailures))]
    public async Task DependencyFailureWhileRecordingTheAdmissionIsReportedAsUnavailable(string failure)
    {
        await using var context = FailingSaveAppDbContext.Create(
            database,
            () => SecurityScenario.InfrastructureFailure(failure));

        var result = await CreatePolicy(context).AdmitLoanCreationAsync(NextAccountId());

        Assert.Equal(OperationAdmissionStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task UnexpectedFailureWhileRecordingTheAdmissionIsPropagated()
    {
        await using var context = FailingSaveAppDbContext.Create(
            database,
            () => new InvalidOperationException("synthetic programming error"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreatePolicy(context).AdmitLoanCreationAsync(NextAccountId()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CallerCancellationWhileRecordingTheAdmissionIsPropagated(bool wrapped)
    {
        using var cancellation = new CancellationTokenSource();
        await using var context = FailingSaveAppDbContext.Create(
            database,
            () => SecurityScenario.CallerCancellation(cancellation, wrapped));

        var exception = await Assert.ThrowsAnyAsync<Exception>(
            () => CreatePolicy(context).AdmitLoanCreationAsync(NextAccountId(), cancellation.Token));

        Assert.IsType(SecurityScenario.CallerCancellationType(wrapped), exception);
    }

    [Fact]
    public void ResultFactoriesClampTheRetryDelay()
    {
        Assert.Equal(1, OperationAdmissionResult.RateLimited(0).RetryAfterSeconds);
        Assert.Equal(OperationAdmissionStatus.Unavailable, OperationAdmissionResult.Unavailable().Status);
        Assert.Equal(OperationAdmissionStatus.Allowed, OperationAdmissionResult.Allowed().Status);
    }

    private OperationAdmissionPolicy CreatePolicy(AppDbContext context, AuthenticationProtectionOptions? options = null) =>
        new(SecurityScenario.Throttle(context, _clock, options), _keyFactory, NullLogger<OperationAdmissionPolicy>.Instance);

    private static int NextAccountId() => Interlocked.Increment(ref _nextAccountId);
}
