using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Npgsql;

namespace Tests.Security;

public sealed class PostgresAuthenticationThrottleValidationTests
{
    [Fact]
    public async Task TryBeginRequiresAtLeastOneThrottleDimension()
    {
        await using var context = CreateInMemoryContext();
        var service = CreateService(context);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => service.TryBeginAsync(null!));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.TryBeginAsync(Array.Empty<AuthenticationThrottleRule>()));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.TryBeginAsync(Enumerable.Repeat(ValidRule(), 7).ToArray()));
    }

    [Fact]
    public async Task TryBeginRejectsNullDimensionsAndUnsupportedScopes()
    {
        await using var context = CreateInMemoryContext();
        var service = CreateService(context);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            service.TryBeginAsync(new AuthenticationThrottleRule[] { null! }));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TryBeginAsync([ValidRule(scope: "not-a-throttle-scope")]));
    }

    [Fact]
    public async Task TryBeginRequiresAThirtyTwoByteKeyHash()
    {
        await using var context = CreateInMemoryContext();
        var service = CreateService(context);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TryBeginAsync([new AuthenticationThrottleRule(
                "login:account", null!, 5, TimeSpan.FromMinutes(15))]));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TryBeginAsync([ValidRule(keyHash: [])]));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TryBeginAsync([ValidRule(keyHash: new byte[31])]));
    }

    [Fact]
    public async Task TryBeginRequiresPositiveLimitAndWindow()
    {
        await using var context = CreateInMemoryContext();
        var service = CreateService(context);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TryBeginAsync([ValidRule(limit: 0)]));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TryBeginAsync([ValidRule(limit: -1)]));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TryBeginAsync([ValidRule(window: TimeSpan.Zero)]));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TryBeginAsync([ValidRule(window: TimeSpan.FromSeconds(-1))]));
    }

    [Fact]
    public async Task AcceptedCooldownMustBePositiveAndCountAcceptedAttempts()
    {
        await using var context = CreateInMemoryContext();
        var service = CreateService(context);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TryBeginAsync([ValidRule(acceptedCooldown: TimeSpan.Zero, countOnAccepted: true)]));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TryBeginAsync([ValidRule(acceptedCooldown: TimeSpan.FromSeconds(-1), countOnAccepted: true)]));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.TryBeginAsync([ValidRule(acceptedCooldown: TimeSpan.FromSeconds(1), countOnAccepted: false)]));
    }

    [Fact]
    public async Task TryBeginRejectsDuplicateScopeAndKeyPairs()
    {
        await using var context = CreateInMemoryContext();
        var service = CreateService(context);
        var first = ValidRule();
        var duplicate = ValidRule();

        await Assert.ThrowsAsync<ArgumentException>(() => service.TryBeginAsync([first, duplicate]));
    }

    [Fact]
    public async Task ValidThrottleRuleReturnsUnavailableWhenPostgresCannotBeReached()
    {
        await using var context = CreateUnavailablePostgresContext();
        var service = CreateService(context);
        var rules = new[]
        {
            ValidRule(scope: "login:ip", keyHash: Enumerable.Repeat((byte)2, 32).ToArray()),
            ValidRule(keyHash: Enumerable.Repeat((byte)1, 32).ToArray()),
            ValidRule(keyHash: Enumerable.Repeat((byte)3, 32).ToArray())
        };

        var result = await service.TryBeginAsync(rules);

        Assert.Equal(AuthenticationThrottleState.Unavailable, result.State);
        Assert.Null(result.Attempt);
    }

    [Fact]
    public async Task CleanupReturnsZeroWhenPostgresCannotBeReached()
    {
        await using var context = CreateUnavailablePostgresContext();
        var service = CreateService(context);

        var removed = await service.CleanupExpiredAsync();

        Assert.Equal(0, removed);
    }

    [Fact]
    public async Task CallerCancellationIsNotConvertedToUnavailable()
    {
        await using var context = CreateUnavailablePostgresContext();
        var service = CreateService(context);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.TryBeginAsync([ValidRule()], cancellation.Token));
    }

    private static PostgresAuthenticationThrottle CreateService(AppDbContext context) =>
        new(context, Options.Create(new AuthenticationProtectionOptions()),
            Mock.Of<IAuthenticationThrottleClock>());

    private static AppDbContext CreateInMemoryContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"PostgresAuthenticationThrottleValidationTests-{Guid.NewGuid():N}")
            .Options);

    private static AppDbContext CreateUnavailablePostgresContext()
    {
        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = 1,
            Database = "synthetic_throttle_test",
            Username = "synthetic",
            Password = "synthetic",
            Timeout = 1,
            CommandTimeout = 1
        };
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection.ConnectionString)
            .Options);
    }

    private static AuthenticationThrottleRule ValidRule(
        string scope = "login:account",
        byte[]? keyHash = null,
        int limit = 5,
        TimeSpan? window = null,
        bool countOnAccepted = false,
        TimeSpan? acceptedCooldown = null) => new(
            scope,
            keyHash ?? Enumerable.Range(0, 32).Select(value => (byte)value).ToArray(),
            limit,
            window ?? TimeSpan.FromMinutes(15),
            countOnAccepted,
            acceptedCooldown);
}
