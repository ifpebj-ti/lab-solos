using System.Data.Common;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.Extensions.Options;
using Moq;
using Tests.Infrastructure;

namespace Tests.Security;

[Collection(SecurityPostgreSqlGroup.Name)]
public sealed class PostgresAuthenticationThrottleBranchTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(60);
    private readonly ControlledTimeProvider _clock = new(SecurityScenario.Instant);

    public async Task InitializeAsync()
    {
        await SecurityDatabase.EnsureMigratedAsync(database);
        await SecurityDatabase.ResetThrottleStateAsync(database);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public void ConstructorRejectsMissingDependencies()
    {
        using var context = SecurityDatabase.CreateUnreachableContext();
        var options = Options.Create(new AuthenticationProtectionOptions());
        var clock = Mock.Of<IAuthenticationThrottleClock>();

        Assert.Throws<ArgumentNullException>(() => new PostgresAuthenticationThrottle(null!, options, clock));
        Assert.Throws<ArgumentNullException>(() => new PostgresAuthenticationThrottle(context, null!, clock));
        Assert.Throws<ArgumentNullException>(() => new PostgresAuthenticationThrottle(context, options, null!));
    }

    public static TheoryData<string> ClockInfrastructureFailures => new()
    {
        "database",
        "timeout",
        "internal-cancel",
        "wrapped-database"
    };

    [Theory]
    [MemberData(nameof(ClockInfrastructureFailures))]
    public async Task ClockInfrastructureFailuresFailClosed(string failure)
    {
        await using var context = SecurityDatabase.CreateContext(database);
        var throttle = Throttle(context, new FailingClock(() => SecurityScenario.InfrastructureFailure(failure)));

        var result = await throttle.TryBeginAsync([Rule(AuthenticationProtectionCapacity.LoginAccount, 1)]);
        var removed = await throttle.CleanupExpiredAsync();

        Assert.Equal(AuthenticationThrottleState.Unavailable, result.State);
        Assert.Null(result.Attempt);
        Assert.Equal(0, removed);
    }

    [Fact]
    public async Task UnexpectedClockFailuresArePropagated()
    {
        await using var context = SecurityDatabase.CreateContext(database);
        var throttle = Throttle(context, new FailingClock(() => new InvalidOperationException("synthetic clock defect")));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => throttle.TryBeginAsync([Rule(AuthenticationProtectionCapacity.LoginAccount, 2)]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => throttle.CleanupExpiredAsync());
    }

    [Fact]
    public async Task CallerCancellationHiddenInsideAnotherFailureIsPropagated()
    {
        using var cancellation = new CancellationTokenSource();
        await using var context = SecurityDatabase.CreateContext(database);
        var throttle = Throttle(context, new FailingClock(
            () => SecurityScenario.CallerCancellation(cancellation, wrapped: true)));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => throttle.TryBeginAsync([Rule(AuthenticationProtectionCapacity.LoginAccount, 3)], cancellation.Token));
    }

    [Fact]
    public async Task CompletionKeepsFutureDeadlinesWhenTheDatabaseClockMovesBackwards()
    {
        var rule = Rule(AuthenticationProtectionCapacity.RecoveryRequestRecipient, 10, limit: 5,
            countOnAccepted: true, acceptedCooldown: Window);
        await using (var first = await BeginAsync([rule]))
        {
            first.Attempt.SetNextEmissionAt(rule.Scope, rule.KeyHash, SecurityScenario.Instant.Add(Window));
            await first.Attempt.CompleteAsync(AuthenticationThrottleOutcome.Accepted);
        }

        _clock.Advance(Window);
        await using (var second = await BeginAsync([rule]))
        {
            _clock.SetUtcNow(SecurityScenario.Instant.AddSeconds(30));
            await second.Attempt.CompleteAsync(AuthenticationThrottleOutcome.Failure);
        }

        _clock.SetUtcNow(SecurityScenario.Instant.AddSeconds(45));
        await using var context = SecurityDatabase.CreateContext(database);
        var blocked = await Throttle(context).TryBeginAsync([rule]);

        Assert.Equal(AuthenticationThrottleState.RateLimited, blocked.State);
        Assert.Equal(15, blocked.RetryAfterSeconds);
    }

    [Fact]
    public async Task ElapsedCooldownAndEmissionDeadlinesNoLongerBlock()
    {
        var rule = Rule(AuthenticationProtectionCapacity.RecoveryRequestRecipient, 11, limit: 5,
            countOnAccepted: true, acceptedCooldown: Window);
        await using (var first = await BeginAsync([rule]))
        {
            first.Attempt.SetNextEmissionAt(rule.Scope, rule.KeyHash, SecurityScenario.Instant.Add(Window));
            await first.Attempt.CompleteAsync(AuthenticationThrottleOutcome.Accepted);
        }

        _clock.Advance(Window + TimeSpan.FromSeconds(1));
        await using var second = await BeginAsync([rule]);
        await second.Attempt.CompleteAsync(AuthenticationThrottleOutcome.Failure);
    }

    [Fact]
    public async Task EmissionDeadlineIsStagedOnlyForTheMatchingScope()
    {
        var account = Rule(AuthenticationProtectionCapacity.LoginAccount, 12);
        var ip = Rule(AuthenticationProtectionCapacity.LoginIp, 12);
        await using (var attempt = await BeginAsync([ip, account]))
        {
            attempt.Attempt.SetNextEmissionAt(ip.Scope, ip.KeyHash, SecurityScenario.Instant.AddSeconds(20));
            await attempt.Attempt.CompleteAsync(AuthenticationThrottleOutcome.Accepted);
        }

        await using var context = SecurityDatabase.CreateContext(database);
        var blocked = await Throttle(context).TryBeginAsync([ip]);
        await using var accountAttempt = await BeginAsync([account]);

        Assert.Equal(AuthenticationThrottleState.RateLimited, blocked.State);
        Assert.Equal(20, blocked.RetryAfterSeconds);
        await accountAttempt.Attempt.CompleteAsync(AuthenticationThrottleOutcome.Accepted);
    }

    [Fact]
    public async Task RetryDelayUsesTheLatestDeadlineAcrossDimensions()
    {
        var account = Rule(AuthenticationProtectionCapacity.LoginAccount, 13, limit: 1, window: TimeSpan.FromSeconds(120));
        var ip = Rule(AuthenticationProtectionCapacity.LoginIp, 13, limit: 1, window: Window);
        await using (var attempt = await BeginAsync([account, ip]))
        {
            await attempt.Attempt.CompleteAsync(AuthenticationThrottleOutcome.Failure);
        }

        await using var context = SecurityDatabase.CreateContext(database);
        var blocked = await Throttle(context).TryBeginAsync([account, ip]);

        Assert.Equal(AuthenticationThrottleState.RateLimited, blocked.State);
        Assert.Equal(120, blocked.RetryAfterSeconds);
    }

    [Fact]
    public async Task CleanupSkipsWorkWhenACapacityRowIsMissing()
    {
        var rule = Rule(AuthenticationProtectionCapacity.AuditExportAdministrator, 14);
        await using (var attempt = await BeginAsync([rule]))
        {
            await attempt.Attempt.CompleteAsync(AuthenticationThrottleOutcome.Failure);
        }

        _clock.Advance(TimeSpan.FromHours(1));
        await SecurityDatabase.ExecuteAsync(database,
            $"DELETE FROM \"AuthenticationProtectionCapacity\" WHERE \"Scope\" = '{AuthenticationProtectionCapacity.AuditQueryAdministrator}';");
        try
        {
            await using var context = SecurityDatabase.CreateContext(database);
            var throttle = Throttle(context);
            Assert.Equal(0, await throttle.CleanupExpiredAsync());
            var allocation = await throttle.TryBeginAsync([Rule(AuthenticationProtectionCapacity.AuditQueryAdministrator, 19)]);
            Assert.Equal(AuthenticationThrottleState.Unavailable, allocation.State);
            Assert.Equal(1L, await SecurityDatabase.ScalarAsync(database,
                "SELECT COUNT(*) FROM \"AuthenticationThrottleBuckets\";"));
        }
        finally
        {
            await SecurityDatabase.ExecuteAsync(database,
                $"INSERT INTO \"AuthenticationProtectionCapacity\" (\"Scope\", \"Allocated\") VALUES ('{AuthenticationProtectionCapacity.AuditQueryAdministrator}', 0) ON CONFLICT DO NOTHING;");
        }
    }

    [Fact]
    public async Task BucketsRemovedBeforeTheyCanBeLockedExhaustTheAllocationRetries()
    {
        var rule = Rule(AuthenticationProtectionCapacity.LoginAccount, 15);
        await using var trigger = await DatabaseTrigger.CreateAsync(database, "t002_drop_inserted_bucket", "AuthenticationThrottleBuckets",
            "AFTER INSERT", $"NEW.\"KeyHash\" = '{ToBytea(rule.KeyHash)}'::bytea",
            "DELETE FROM \"AuthenticationThrottleBuckets\" WHERE \"Scope\" = NEW.\"Scope\" AND \"KeyHash\" = NEW.\"KeyHash\"; RETURN NULL;");
        await using var context = SecurityDatabase.CreateContext(database);

        var result = await Throttle(context).TryBeginAsync([rule]);

        Assert.Equal(AuthenticationThrottleState.Unavailable, result.State);
        Assert.Null(result.Attempt);
    }

    [Fact]
    public async Task ABucketThatCannotBeUpdatedFailsTheCompletion()
    {
        var rule = Rule(AuthenticationProtectionCapacity.LoginAccount, 16);
        await using var trigger = await DatabaseTrigger.CreateAsync(database, "t002_skip_bucket_update", "AuthenticationThrottleBuckets",
            "BEFORE UPDATE", $"OLD.\"KeyHash\" = '{ToBytea(rule.KeyHash)}'::bytea", "RETURN NULL;");
        await using var attempt = await BeginAsync([rule]);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => attempt.Attempt.CompleteAsync(AuthenticationThrottleOutcome.Failure));

        Assert.Contains("disappeared", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InconsistentCapacityIncrementIsNotReportedAsAnInfrastructureFailure()
    {
        await using var trigger = await DatabaseTrigger.CreateAsync(database, "t002_skip_capacity_increment", "AuthenticationProtectionCapacity",
            "BEFORE UPDATE", $"OLD.\"Scope\" = '{AuthenticationProtectionCapacity.AuditQueryAdministrator}' AND NEW.\"Allocated\" > OLD.\"Allocated\"",
            "RETURN NULL;");
        await using var context = SecurityDatabase.CreateContext(database);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Throttle(context).TryBeginAsync([Rule(AuthenticationProtectionCapacity.AuditQueryAdministrator, 17)]));

        Assert.Contains("capacity", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task InconsistentCapacityReleaseDuringCleanupIsPropagated()
    {
        var rule = Rule(AuthenticationProtectionCapacity.AuditQueryAdministrator, 18);
        await using (var attempt = await BeginAsync([rule]))
        {
            await attempt.Attempt.CompleteAsync(AuthenticationThrottleOutcome.Failure);
        }

        _clock.Advance(TimeSpan.FromHours(1));
        await using var trigger = await DatabaseTrigger.CreateAsync(database, "t002_skip_capacity_release", "AuthenticationProtectionCapacity",
            "BEFORE UPDATE", $"OLD.\"Scope\" = '{AuthenticationProtectionCapacity.AuditQueryAdministrator}' AND NEW.\"Allocated\" < OLD.\"Allocated\"",
            "RETURN NULL;");
        await using var context = SecurityDatabase.CreateContext(database);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Throttle(context).CleanupExpiredAsync());

        Assert.Contains("inconsistent", exception.Message, StringComparison.Ordinal);
    }

    private PostgresAuthenticationThrottle Throttle(AppDbContext context, IAuthenticationThrottleClock? clock = null) =>
        new(context, Options.Create(new AuthenticationProtectionOptions()),
            clock ?? new TimeProviderAuthenticationThrottleClock(_clock));

    private async Task<StartedAttempt> BeginAsync(IReadOnlyCollection<AuthenticationThrottleRule> rules)
    {
        var context = SecurityDatabase.CreateContext(database);
        var result = await Throttle(context).TryBeginAsync(rules);
        Assert.Equal(AuthenticationThrottleState.Allowed, result.State);
        return new StartedAttempt(context, result.Attempt!);
    }

    private static AuthenticationThrottleRule Rule(
        string scope,
        int seed,
        int limit = 5,
        TimeSpan? window = null,
        bool countOnAccepted = false,
        TimeSpan? acceptedCooldown = null) =>
        new(scope, SecurityScenario.Key(seed), limit, window ?? Window, countOnAccepted, acceptedCooldown);

    private static string ToBytea(byte[] value) => "\\x" + Convert.ToHexString(value).ToLowerInvariant();

    private sealed class StartedAttempt(AppDbContext context, AuthenticationThrottleAttempt attempt) : IAsyncDisposable
    {
        public AuthenticationThrottleAttempt Attempt { get; } = attempt;

        public async ValueTask DisposeAsync()
        {
            await Attempt.DisposeAsync();
            await context.DisposeAsync();
        }
    }

    private sealed class FailingClock(Func<Exception> failure) : IAuthenticationThrottleClock
    {
        public Task<DateTimeOffset> GetUtcNowAsync(
            DbConnection connection,
            DbTransaction transaction,
            CancellationToken cancellationToken = default) =>
            Task.FromException<DateTimeOffset>(failure());
    }

    /// <summary>Gatilho temporário que simula corrupção ou corrida concorrente no banco de teste.</summary>
    private sealed class DatabaseTrigger(IPostgreSqlDatabaseFixture database, string name, string table) : IAsyncDisposable
    {
        public static async Task<DatabaseTrigger> CreateAsync(
            IPostgreSqlDatabaseFixture database,
            string name,
            string table,
            string timing,
            string condition,
            string body)
        {
            await SecurityDatabase.ExecuteAsync(database, $"""
                CREATE OR REPLACE FUNCTION {name}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN {body} END $$;
                CREATE TRIGGER {name} {timing} ON "{table}" FOR EACH ROW WHEN ({condition}) EXECUTE FUNCTION {name}();
                """);
            return new DatabaseTrigger(database, name, table);
        }

        public async ValueTask DisposeAsync() =>
            await SecurityDatabase.ExecuteAsync(database,
                $"DROP TRIGGER IF EXISTS {name} ON \"{table}\"; DROP FUNCTION IF EXISTS {name}();");
    }
}
