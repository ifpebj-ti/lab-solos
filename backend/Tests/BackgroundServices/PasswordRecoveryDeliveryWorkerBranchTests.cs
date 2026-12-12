using System.Net.Mail;
using LabSolos_Server_DotNet8.BackgroundServices;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tests.Infrastructure;
using Tests.Repositories;

namespace Tests.BackgroundServices;

/// <summary>
/// Ramos do processamento de reservas do worker de recuperação contra PostgreSQL real, com emissão
/// de código e envio de e-mail roteirizados pelo teste.
/// </summary>
[Collection(RepositoryPostgreSqlGroup.Name)]
public sealed class PasswordRecoveryDeliveryWorkerBranchTests(PostgreSqlContainerFixture database)
{
    private const int ProcessingFailureEventId = 1801;
    private const int DeliveryFailureEventId = 1802;
    private const int PermanentDeliveryFailureEventId = 1803;

    [Theory]
    [InlineData("NULL")]
    [InlineData("clock_timestamp() - interval '1 minute'")]
    public async Task EligibleRequestIssuesEncodedMessageAndCompletesWhenNoEmissionIsPending(string nextEmission)
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        const string email = "eligible@worker.example.test";
        var userId = await harness.AddUserAsync(email);
        await harness.SeedRecipientBucketAsync(email, nextEmission);
        var jobId = await harness.EnqueueRequestAsync(email);
        harness.Credentials.Issue = (id, expected) => Task.FromResult<PasswordResetDeliveryIssue?>(
            new(id, expected, "Ana <Lab>", "token&123", 0, harness.Clock.GetUtcNow().AddMinutes(15)));

        Assert.Equal(1, await harness.CreateWorker().ProcessPendingAsync());

        var (to, body) = Assert.Single(harness.Email.Sent);
        Assert.Equal(email, to);
        Assert.Contains("Ana &lt;Lab&gt;", body, StringComparison.Ordinal);
        Assert.Contains("token&amp;123", body, StringComparison.Ordinal);
        var job = await harness.ReadJobAsync(jobId);
        Assert.Equal("Completed", job.Status);
        Assert.Equal(0, job.CiphertextLength);
        Assert.True(userId > 0);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{\"email\":\"\"}")]
    [InlineData("{\"email\":\"   \"}")]
    [InlineData("{\"email\":\"not-an-address\"}")]
    [InlineData("{\"email\":\"Display Name <user@worker.example.test>\"}")]
    [InlineData("{\"email\":\"control\\u0001@worker.example.test\"}")]
    public async Task UnusableRequestPayloadIsCompletedWithoutIssuingOrSending(string requestJson)
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        var issued = false;
        harness.Credentials.Issue = (_, _) =>
        {
            issued = true;
            return Task.FromResult<PasswordResetDeliveryIssue?>(null);
        };
        var jobId = await harness.EnqueueRequestAsync("unusable@worker.example.test", requestJson);

        Assert.Equal(1, await harness.CreateWorker().ProcessPendingAsync());

        Assert.False(issued);
        Assert.Empty(harness.Email.Sent);
        Assert.Equal("Completed", (await harness.ReadJobAsync(jobId)).Status);
    }

    [Fact]
    public async Task RequestWithOverlongEmailIsCompletedWithoutIssuing()
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        var overlong = new string('a', 250) + "@worker.example.test";
        var jobId = await harness.EnqueueRequestAsync(overlong);

        Assert.Equal(1, await harness.CreateWorker().ProcessPendingAsync());

        Assert.Empty(harness.Email.Sent);
        Assert.Equal("Completed", (await harness.ReadJobAsync(jobId)).Status);
    }

    [Fact]
    public async Task LeaseLostBeforePayloadReplacementRollsBackWithoutSending()
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        const string email = "lease-lost@worker.example.test";
        await harness.AddUserAsync(email);
        await harness.SeedRecipientBucketAsync(email, "NULL");
        var jobId = await harness.EnqueueRequestAsync(email);
        harness.Credentials.Issue = async (id, expected) =>
        {
            await harness.ExecuteAsync(
                "UPDATE \"PasswordRecoveryJobs\" SET \"LeaseUntil\" = clock_timestamp() - interval '1 second';");
            return new PasswordResetDeliveryIssue(id, expected, "Synthetic", "token", 0, harness.Clock.GetUtcNow().AddMinutes(15));
        };

        Assert.Equal(1, await harness.CreateWorker().ProcessPendingAsync());

        Assert.Empty(harness.Email.Sent);
        var job = await harness.ReadJobAsync(jobId);
        Assert.Equal("Processing", job.Status);
        Assert.True(job.CiphertextLength > 0);
    }

    [Fact]
    public async Task ProcessingFailureWhileIssuingIsLoggedAndLeavesTheLeaseToExpire()
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        const string email = "issue-timeout@worker.example.test";
        await harness.AddUserAsync(email);
        await harness.SeedRecipientBucketAsync(email, "NULL");
        var jobId = await harness.EnqueueRequestAsync(email);
        harness.Credentials.Issue = (_, _) => Task.FromException<PasswordResetDeliveryIssue?>(new TimeoutException("synthetic"));

        Assert.Equal(1, await harness.CreateWorker().ProcessPendingAsync());

        Assert.Equal((LogLevel.Warning, ProcessingFailureEventId), Assert.Single(harness.Logger.Entries));
        var job = await harness.ReadJobAsync(jobId);
        Assert.Equal("Processing", job.Status);
        Assert.True(job.HasLease);
    }

    [Fact]
    public async Task UnexpectedFailureWhileIssuingEscapesTheBatch()
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        const string email = "issue-defect@worker.example.test";
        await harness.AddUserAsync(email);
        await harness.SeedRecipientBucketAsync(email, "NULL");
        await harness.EnqueueRequestAsync(email);
        harness.Credentials.Issue = (_, _) => Task.FromException<PasswordResetDeliveryIssue?>(new NotSupportedException("synthetic"));

        await Assert.ThrowsAsync<NotSupportedException>(() => harness.CreateWorker().ProcessPendingAsync());

        Assert.Empty(harness.Logger.Entries);
    }

    [Fact]
    public async Task LeaseExpiringWhileWaitingForTheEmissionLockIsNotRescheduled()
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(
            database,
            options => options.Delivery.LeaseSeconds = 1);
        const string email = "slow-bucket@worker.example.test";
        await harness.SeedRecipientBucketAsync(email, "clock_timestamp() + interval '10 minutes'");
        var jobId = await harness.EnqueueRequestAsync(email);

        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var holdBucket = connection.CreateCommand())
        {
            holdBucket.Transaction = transaction;
            holdBucket.CommandText = "SELECT 1 FROM \"AuthenticationThrottleBuckets\" FOR UPDATE;";
            await holdBucket.ExecuteNonQueryAsync();
        }

        var processing = harness.CreateWorker().ProcessPendingAsync();
        // Sincroniza com o banco: o worker precisa estar bloqueado no bucket e o lease de 1 s vencido.
        await WaitForDatabaseAsync(
            "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND pid <> pg_backend_pid());");
        await WaitForDatabaseAsync(
            $"SELECT \"LeaseUntil\" <= clock_timestamp() FROM \"PasswordRecoveryJobs\" WHERE \"Id\" = '{jobId}';");
        await transaction.CommitAsync();
        Assert.Equal(1, await processing.WaitAsync(TimeSpan.FromSeconds(10)));

        var job = await harness.ReadJobAsync(jobId);
        Assert.Equal("Processing", job.Status);
        Assert.Equal(0, job.Attempts);
        Assert.True(job.HasLease);
    }

    [Fact]
    public async Task DeliveryJobWithoutUserIsCompletedWithoutValidatingTheCode()
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        const string email = "orphan@worker.example.test";
        var userId = await harness.AddUserAsync(email);
        var validated = false;
        harness.Credentials.IsCurrent = (_, _, _, _) => validated = true;
        var jobId = await harness.EnqueueDeliveryAsync(new(email, "Synthetic", "token"), userId);
        await harness.ExecuteAsync($"UPDATE \"PasswordRecoveryJobs\" SET \"UserId\" = NULL WHERE \"Id\" = '{jobId}';");

        Assert.Equal(1, await harness.CreateWorker().ProcessPendingAsync());

        Assert.False(validated);
        Assert.Empty(harness.Email.Sent);
        Assert.Equal("Completed", (await harness.ReadJobAsync(jobId)).Status);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{\"email\":\"delivery@worker.example.test\",\"name\":\"Synthetic\",\"token\":\"   \"}")]
    [InlineData("{\"email\":\"invalid address\",\"name\":\"Synthetic\",\"token\":\"token\"}")]
    public async Task UnusableDeliveryPayloadIsCompletedWithoutSending(string deliveryJson)
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        var userId = await harness.AddUserAsync("delivery@worker.example.test");
        var jobId = await harness.EnqueueDeliveryAsync(
            new("delivery@worker.example.test", "Synthetic", "token"), userId, rawJson: deliveryJson);

        Assert.Equal(1, await harness.CreateWorker().ProcessPendingAsync());

        Assert.Empty(harness.Email.Sent);
        Assert.Equal("Completed", (await harness.ReadJobAsync(jobId)).Status);
    }

    [Theory]
    [InlineData("io")]
    [InlineData("timeout")]
    [InlineData("canceled")]
    [InlineData("db")]
    [InlineData("db-update")]
    public async Task TransientSendFailureSchedulesTheFirstRetryAfterThirtySeconds(string kind)
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        var jobId = await EnqueueDeliverableAsync(harness, "transient@worker.example.test");
        harness.Email.Failure = _ => BackgroundFailures.Create(kind);
        var before = harness.Clock.GetUtcNow();

        Assert.Equal(1, await harness.CreateWorker().ProcessPendingAsync());

        var job = await harness.ReadJobAsync(jobId);
        Assert.Equal("Pending", job.Status);
        Assert.Equal(1, job.Attempts);
        Assert.True(job.CiphertextLength > 0);
        Assert.InRange((job.NextAttemptAt - before).TotalSeconds, 29.9, 30.1);
        Assert.Equal((LogLevel.Warning, DeliveryFailureEventId), Assert.Single(harness.Logger.Entries));
    }

    [Fact]
    public async Task SecondTransientFailureWaitsTwoMinutes()
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        var jobId = await EnqueueDeliverableAsync(harness, "second-retry@worker.example.test");
        await harness.ExecuteAsync($"UPDATE \"PasswordRecoveryJobs\" SET \"Attempts\" = 1 WHERE \"Id\" = '{jobId}';");
        harness.Email.Failure = _ => new SmtpException("synthetic");
        var before = harness.Clock.GetUtcNow();

        Assert.Equal(1, await harness.CreateWorker().ProcessPendingAsync());

        var job = await harness.ReadJobAsync(jobId);
        Assert.Equal("Pending", job.Status);
        Assert.Equal(2, job.Attempts);
        Assert.InRange((job.NextAttemptAt - before).TotalSeconds, 119.9, 120.1);
    }

    [Fact]
    public async Task TransientFailureAtTheConfiguredAttemptLimitFailsTheJobAndScrubsIt()
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(
            database,
            options => options.Delivery.MaxAttempts = 1);
        var jobId = await EnqueueDeliverableAsync(harness, "attempt-limit@worker.example.test");
        harness.Email.Failure = _ => new SmtpException("synthetic");

        Assert.Equal(1, await harness.CreateWorker().ProcessPendingAsync());

        var job = await harness.ReadJobAsync(jobId);
        Assert.Equal("Failed", job.Status);
        Assert.Equal(1, job.Attempts);
        Assert.Equal(0, job.CiphertextLength);
    }

    [Theory]
    [InlineData("invalid-operation")]
    [InlineData("format")]
    [InlineData("argument")]
    public async Task PermanentSendFailureFailsTheJobWithoutAnotherAttempt(string kind)
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        var jobId = await EnqueueDeliverableAsync(harness, "permanent@worker.example.test");
        harness.Email.Failure = _ => BackgroundFailures.Create(kind);

        Assert.Equal(1, await harness.CreateWorker().ProcessPendingAsync());

        var job = await harness.ReadJobAsync(jobId);
        Assert.Equal("Failed", job.Status);
        Assert.Equal(0, job.CiphertextLength);
        Assert.Equal((LogLevel.Warning, PermanentDeliveryFailureEventId), Assert.Single(harness.Logger.Entries));
    }

    [Fact]
    public async Task UnexpectedSendFailureEscapesWithoutSchedulingRetry()
    {
        await using var harness = await RecoveryWorkerHarness.CreateAsync(database);
        var jobId = await EnqueueDeliverableAsync(harness, "send-defect@worker.example.test");
        harness.Email.Failure = _ => new NotSupportedException("synthetic");

        await Assert.ThrowsAsync<NotSupportedException>(() => harness.CreateWorker().ProcessPendingAsync());

        var job = await harness.ReadJobAsync(jobId);
        Assert.Equal("Processing", job.Status);
        Assert.Equal(0, job.Attempts);
    }

    private static async Task<Guid> EnqueueDeliverableAsync(RecoveryWorkerHarness harness, string email)
    {
        var userId = await harness.AddUserAsync(email);
        return await harness.EnqueueDeliveryAsync(new PasswordRecoveryDeliveryPayload(email, "Synthetic", "token"), userId);
    }

    private async Task WaitForDatabaseAsync(string condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!Equals(await RepositoryDatabase.ScalarAsync(database, condition), true))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }
}
