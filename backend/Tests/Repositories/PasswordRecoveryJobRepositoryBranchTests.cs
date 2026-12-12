using System.Security.Cryptography;
using System.Text;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.EntityFrameworkCore;
using Tests.Infrastructure;

namespace Tests.Repositories;

/// <summary>Validações, transação compartilhada, capacidade inconsistente e conflitos da fila de recuperação.</summary>
[Collection(RepositoryPostgreSqlGroup.Name)]
public sealed class PasswordRecoveryJobRepositoryBranchTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    private static readonly byte[] EncryptionKey = Enumerable.Range(40, 32).Select(value => (byte)value).ToArray();
    private ControlledTimeProvider _clock = null!;

    public async Task InitializeAsync()
    {
        await RepositoryDatabase.ResetAsync(database);
        // A fila compara com clock_timestamp() do contêiner; o relógio do teste parte do relógio do banco
        // para não depender da diferença entre o relógio do host e o do contêiner.
        var databaseNow = (DateTime)(await RepositoryDatabase.ScalarAsync(database, "SELECT clock_timestamp();"))!;
        _clock = new ControlledTimeProvider(
            new DateTimeOffset(DateTime.SpecifyKind(databaseNow, DateTimeKind.Utc)).AddSeconds(-1));
    }

    public async Task DisposeAsync()
    {
        await RepositoryDatabase.ExecuteAsync(database, """
            DROP TRIGGER IF EXISTS t004_conflicting_recovery_insert ON "PasswordRecoveryJobs";
            DROP FUNCTION IF EXISTS t004_conflicting_recovery_insert();
            """);
        await RepositoryDatabase.ExecuteAsync(database, """
            INSERT INTO "AuthenticationProtectionCapacity" ("Scope", "Allocated")
            SELECT 'recovery-jobs', 0
            WHERE NOT EXISTS (SELECT 1 FROM "AuthenticationProtectionCapacity" WHERE "Scope" = 'recovery-jobs');
            UPDATE "AuthenticationProtectionCapacity" SET "Allocated" = 0 WHERE "Scope" = 'recovery-jobs';
            """);
    }

    [Fact]
    public void ConstructorRejectsMissingDependenciesAndDefaultsTheClock()
    {
        using var context = RepositoryDatabase.CreateContext(database);
        var protector = Protector();

        Assert.Throws<ArgumentNullException>(() => new PasswordRecoveryJobRepository(null!, protector));
        Assert.Throws<ArgumentNullException>(() => new PasswordRecoveryJobRepository(context, null!));
        Assert.NotNull(new PasswordRecoveryJobRepository(context, protector));
    }

    [Theory]
    [InlineData(0, 60)]
    [InlineData(11, 60)]
    [InlineData(1, 0)]
    [InlineData(1, 601)]
    public async Task ReserveBatchRejectsInvalidBatchOrLease(int batchSize, int leaseSeconds)
    {
        await using var context = RepositoryDatabase.CreateContext(database);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Repository(context).ReserveBatchAsync(batchSize, TimeSpan.FromSeconds(leaseSeconds)));
    }

    [Fact]
    public async Task MaintenanceOperationsRejectOutOfRangeArguments()
    {
        await using var context = RepositoryDatabase.CreateContext(database);
        var repository = Repository(context);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.TryScheduleRetryAsync(Guid.NewGuid(), Guid.NewGuid(), 0, _clock.GetUtcNow()));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.TryScheduleRetryAsync(Guid.NewGuid(), Guid.NewGuid(), 4, _clock.GetUtcNow()));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.CleanupExpiredAsync(0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.CleanupExpiredAsync(501));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.CancelForUserAsync(0));
    }

    public static TheoryData<string, RecoveryPayloadPurpose, int?, long?, int> InvalidPayloadContexts() => new()
    {
        { "empty-job", RecoveryPayloadPurpose.Request, null, null, 5 },
        { "empty-lease", RecoveryPayloadPurpose.Request, null, null, 5 },
        { "request-with-user", RecoveryPayloadPurpose.Request, 1, null, 5 },
        { "request-with-session", RecoveryPayloadPurpose.Request, null, 0L, 5 },
        { "delivery-without-user", RecoveryPayloadPurpose.Delivery, null, 0L, 5 },
        { "delivery-with-zero-user", RecoveryPayloadPurpose.Delivery, 0, 0L, 5 },
        { "delivery-without-session", RecoveryPayloadPurpose.Delivery, 1, null, 5 },
        { "delivery-negative-session", RecoveryPayloadPurpose.Delivery, 1, -1L, 5 },
        { "other-purpose", RecoveryPayloadPurpose.EmailChangeNotice, null, null, 5 },
        { "expired", RecoveryPayloadPurpose.Request, null, null, -1 }
    };

    [Theory]
    [MemberData(nameof(InvalidPayloadContexts))]
    public async Task PayloadReplacementRejectsInconsistentContextBeforeTouchingTheDatabase(
        string scenario,
        RecoveryPayloadPurpose purpose,
        int? userId,
        long? sessionVersion,
        int expiresInMinutes)
    {
        await using var context = RepositoryDatabase.CreateContext(database);
        var jobId = scenario == "empty-job" ? Guid.Empty : Guid.NewGuid();
        var leaseId = scenario == "empty-lease" ? Guid.Empty : Guid.NewGuid();

        var error = await Assert.ThrowsAnyAsync<ArgumentException>(() => Repository(context).TryReplacePayloadAsync(
            jobId,
            leaseId,
            Encoding.UTF8.GetBytes("payload"),
            purpose,
            userId,
            sessionVersion,
            _clock.GetUtcNow().AddMinutes(expiresInMinutes)));

        Assert.Equal(scenario == "expired", error is ArgumentOutOfRangeException);
    }

    [Theory]
    [InlineData(31, 32, 7, 5)]
    [InlineData(32, 33, 7, 5)]
    [InlineData(32, 32, 0, 5)]
    [InlineData(32, 32, 7, 0)]
    public async Task EnqueueRejectsMalformedAdmissionAndRollsBackItsTransaction(
        int deliveryHashLength,
        int recipientHashLength,
        int payloadLength,
        int expiresInMinutes)
    {
        await using var context = RepositoryDatabase.CreateContext(database);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => Repository(context).EnqueueOrCoalesceAsync(
            new byte[deliveryHashLength],
            new byte[recipientHashLength],
            new byte[payloadLength],
            _clock.GetUtcNow().AddMinutes(expiresInMinutes)));

        Assert.Null(context.Database.CurrentTransaction);
        Assert.Equal(0L, await RepositoryDatabase.ScalarAsync(database, "SELECT COUNT(*) FROM \"PasswordRecoveryJobs\";"));
    }

    [Fact]
    public async Task OperationsJoinTheCallerTransactionAndAreDiscardedWithIt()
    {
        await using var context = RepositoryDatabase.CreateContext(database);
        var repository = Repository(context);

        await using (var transaction = await context.Database.BeginTransactionAsync())
        {
            var result = await repository.EnqueueOrCoalesceAsync(Hash("joined"), Hash("joined-recipient"), new byte[] { 1, 2, 3 }, _clock.GetUtcNow().AddMinutes(5));
            Assert.Equal(RecoveryJobEnqueueStatus.Enqueued, result.Status);
            Assert.Same(transaction, context.Database.CurrentTransaction);
            await transaction.RollbackAsync();
        }

        Assert.Equal(0L, await RepositoryDatabase.ScalarAsync(database, "SELECT COUNT(*) FROM \"PasswordRecoveryJobs\";"));
        Assert.Equal(0, await ReadAllocatedAsync());
    }

    [Fact]
    public async Task MissingCapacityRowMakesTheQueueUnavailable()
    {
        await RepositoryDatabase.ExecuteAsync(database,
            "DELETE FROM \"AuthenticationProtectionCapacity\" WHERE \"Scope\" = 'recovery-jobs';");
        await using var context = RepositoryDatabase.CreateContext(database);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Repository(context).CleanupExpiredAsync());

        Assert.Contains("not initialized", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CapacityAboveTheQueueLimitIsRejectedAsInconsistent()
    {
        await RepositoryDatabase.ExecuteAsync(database,
            "UPDATE \"AuthenticationProtectionCapacity\" SET \"Allocated\" = 5001 WHERE \"Scope\" = 'recovery-jobs';");
        await using var context = RepositoryDatabase.CreateContext(database);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Repository(context).CancelForUserAsync(1));

        Assert.Contains("inconsistent", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CompletionWithDriftedCapacityRollsBackTheStateChange()
    {
        await using var context = RepositoryDatabase.CreateContext(database);
        var repository = Repository(context);
        await repository.EnqueueOrCoalesceAsync(Hash("drift"), Hash("drift-recipient"), new byte[] { 1 }, _clock.GetUtcNow().AddMinutes(5));
        var reservation = Assert.Single(await repository.ReserveBatchAsync(1));
        await RepositoryDatabase.ExecuteAsync(database,
            "UPDATE \"AuthenticationProtectionCapacity\" SET \"Allocated\" = 0 WHERE \"Scope\" = 'recovery-jobs';");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.TryCompleteAsync(reservation.Id, reservation.LeaseId));

        Assert.Equal("Processing", await RepositoryDatabase.ScalarAsync(database,
            $"SELECT \"Status\" FROM \"PasswordRecoveryJobs\" WHERE \"Id\" = '{reservation.Id}';"));
    }

    [Fact]
    public async Task AdmissionFailsWhenCapacityChangesBetweenLockAndIncrement()
    {
        await using var context = RepositoryDatabase.CreateContext(database);
        await RepositoryDatabase.ExecuteAsync(database, """
            CREATE FUNCTION t004_conflicting_recovery_insert() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                UPDATE "AuthenticationProtectionCapacity" SET "Allocated" = 5000 WHERE "Scope" = 'recovery-jobs';
                RETURN NEW;
            END $$;
            CREATE TRIGGER t004_conflicting_recovery_insert BEFORE INSERT ON "PasswordRecoveryJobs"
            FOR EACH ROW EXECUTE FUNCTION t004_conflicting_recovery_insert();
            """);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Repository(context).EnqueueOrCoalesceAsync(
            Hash("capacity-race"), Hash("capacity-race-recipient"), new byte[] { 1 }, _clock.GetUtcNow().AddMinutes(5)));

        Assert.Contains("changed during admission", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, await ReadAllocatedAsync());
        Assert.Equal(0L, await RepositoryDatabase.ScalarAsync(database, "SELECT COUNT(*) FROM \"PasswordRecoveryJobs\";"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InsertConflictCoalescesIntoTheActiveJobOrFailsWhenNoneIsUsable(bool conflictingJobIsActive)
    {
        var conflictingExpiry = conflictingJobIsActive ? "clock_timestamp() + interval '5 minutes'" : "clock_timestamp()";
        await RepositoryDatabase.ExecuteAsync(database, $$"""
            CREATE FUNCTION t004_conflicting_recovery_insert() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF pg_trigger_depth() = 1 THEN
                    INSERT INTO "PasswordRecoveryJobs"
                        ("Id", "DeliveryKeyHash", "RecipientKeyHash", "PayloadCiphertext", "PayloadNonce", "PayloadTag",
                         "EncryptionKeyId", "CreatedAt", "ExpiresAt", "NextAttemptAt", "Status", "Attempts")
                    VALUES ('00000000-0000-0000-0000-0000000000a4', NEW."DeliveryKeyHash", NEW."RecipientKeyHash",
                            NEW."PayloadCiphertext", NEW."PayloadNonce", NEW."PayloadTag", NEW."EncryptionKeyId",
                            clock_timestamp() - interval '1 minute', {{conflictingExpiry}}, clock_timestamp(), 'Pending', 0);
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER t004_conflicting_recovery_insert BEFORE INSERT ON "PasswordRecoveryJobs"
            FOR EACH ROW EXECUTE FUNCTION t004_conflicting_recovery_insert();
            """);
        await using var context = RepositoryDatabase.CreateContext(database);
        var repository = Repository(context);
        var admission = repository.EnqueueOrCoalesceAsync(
            Hash("insert-conflict"), Hash("insert-conflict-recipient"), new byte[] { 1 }, _clock.GetUtcNow().AddMinutes(5));

        if (conflictingJobIsActive)
        {
            var result = await admission;
            Assert.Equal(RecoveryJobEnqueueStatus.Coalesced, result.Status);
            Assert.Equal(Guid.Parse("00000000-0000-0000-0000-0000000000a4"), result.JobId);
        }
        else
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => admission);
            Assert.Contains("could not be admitted", error.Message, StringComparison.Ordinal);
            Assert.Equal(0L, await RepositoryDatabase.ScalarAsync(database, "SELECT COUNT(*) FROM \"PasswordRecoveryJobs\";"));
        }
    }

    [Fact]
    public async Task RetryForUnknownLeaseReportsNoChangeAndKeepsCapacity()
    {
        await using var context = RepositoryDatabase.CreateContext(database);
        var repository = Repository(context);
        await repository.EnqueueOrCoalesceAsync(Hash("unknown-lease"), Hash("unknown-lease-recipient"), new byte[] { 1 }, _clock.GetUtcNow().AddMinutes(5));
        var reservation = Assert.Single(await repository.ReserveBatchAsync(1));

        Assert.False(await repository.TryScheduleRetryAsync(reservation.Id, Guid.NewGuid(), 1, _clock.GetUtcNow().AddSeconds(30)));
        Assert.False(await repository.TryCompleteAsync(reservation.Id, Guid.NewGuid()));
        Assert.Equal(0, await repository.CancelForUserAsync(123_456));

        Assert.Equal(1, await ReadAllocatedAsync());
    }

    private PasswordRecoveryJobRepository Repository(AppDbContext context) => new(context, Protector(), _clock);

    private static RecoveryPayloadProtector Protector() => new(new SyntheticKeyProvider());

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private async Task<int> ReadAllocatedAsync() => Convert.ToInt32(
        await RepositoryDatabase.ScalarAsync(database,
            "SELECT \"Allocated\" FROM \"AuthenticationProtectionCapacity\" WHERE \"Scope\" = 'recovery-jobs';"),
        System.Globalization.CultureInfo.InvariantCulture);

    private sealed class SyntheticKeyProvider : IRecoveryEncryptionKeyProvider
    {
        public string ActiveKeyId => "t004-repository-key";

        public byte[] CopyKey(string keyId) =>
            string.Equals(keyId, ActiveKeyId, StringComparison.Ordinal)
                ? (byte[])EncryptionKey.Clone()
                : throw new CryptographicException("Unknown synthetic key.");
    }
}
