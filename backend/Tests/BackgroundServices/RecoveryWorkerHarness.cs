using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LabSolos_Server_DotNet8.BackgroundServices;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Tests.Infrastructure;
using Tests.Repositories;

namespace Tests.BackgroundServices;

/// <summary>
/// Monta o worker de entrega de recuperação sobre o PostgreSQL da coleção de repositórios, com
/// serviço de credenciais e e-mail controlados pelo teste. Nenhum dado real é usado.
/// </summary>
public sealed class RecoveryWorkerHarness : IAsyncDisposable
{
    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);
    private static readonly byte[] EncryptionKey = Enumerable.Range(10, 32).Select(value => (byte)value).ToArray();
    private readonly IPostgreSqlDatabaseFixture _database;

    private RecoveryWorkerHarness(
        IPostgreSqlDatabaseFixture database,
        DateTimeOffset databaseNow,
        Action<AuthenticationProtectionOptions>? configure)
    {
        _database = database;
        Options = new AuthenticationProtectionOptions();
        configure?.Invoke(Options);
        // O relógio do teste parte do relógio do banco para que a fila (que compara com clock_timestamp())
        // não dependa de diferença entre o relógio do host e o do contêiner.
        Clock = new ControlledTimeProvider(databaseNow.AddSeconds(-1));
        var services = new ServiceCollection();
        services.AddScoped(_ => RepositoryDatabase.CreateContext(database));
        services.AddSingleton<IRecoveryEncryptionKeyProvider>(new SyntheticKeyProvider());
        services.AddSingleton<RecoveryPayloadProtector>();
        services.AddScoped(provider => new PasswordRecoveryJobRepository(
            provider.GetRequiredService<AppDbContext>(),
            provider.GetRequiredService<RecoveryPayloadProtector>(),
            Clock));
        services.AddSingleton<ICredentialService>(Credentials);
        services.AddSingleton<IEmailService>(Email);
        Provider = services.BuildServiceProvider();
    }

    public AuthenticationProtectionOptions Options { get; }

    public ControlledTimeProvider Clock { get; }

    public ScriptedCredentialService Credentials { get; } = new();

    public ScriptedEmailService Email { get; } = new();

    public EventRecordingLogger<PasswordRecoveryDeliveryWorker> Logger { get; } = new();

    public ServiceProvider Provider { get; }

    public static async Task<RecoveryWorkerHarness> CreateAsync(
        IPostgreSqlDatabaseFixture database,
        Action<AuthenticationProtectionOptions>? configure = null)
    {
        await RepositoryDatabase.ResetAsync(database);
        await RepositoryDatabase.ExecuteAsync(database, "DELETE FROM \"Usuarios\" WHERE \"Email\" LIKE '%@worker.example.test';");
        var databaseNow = (DateTime)(await RepositoryDatabase.ScalarAsync(database, "SELECT clock_timestamp();"))!;
        return new RecoveryWorkerHarness(database, new DateTimeOffset(DateTime.SpecifyKind(databaseNow, DateTimeKind.Utc)), configure);
    }

    public PasswordRecoveryDeliveryWorker CreateWorker() => new(
        Provider.GetRequiredService<IServiceScopeFactory>(),
        Microsoft.Extensions.Options.Options.Create(Options),
        Clock,
        Logger);

    public static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    public async Task<Guid> EnqueueRequestAsync(
        string email,
        string? rawJson = null,
        DateTimeOffset? expiresAt = null)
    {
        var payload = rawJson is null
            ? JsonSerializer.SerializeToUtf8Bytes(new PasswordRecoveryRequestPayload(email), PayloadJson)
            : Encoding.UTF8.GetBytes(rawJson);
        await using var scope = Provider.CreateAsyncScope();
        var jobs = scope.ServiceProvider.GetRequiredService<PasswordRecoveryJobRepository>();
        var result = await jobs.EnqueueOrCoalesceAsync(
            Hash("delivery:" + email + ":" + Guid.NewGuid()),
            RecipientKey(email),
            payload,
            expiresAt ?? Clock.GetUtcNow().AddMinutes(15));
        Assert.Equal(RecoveryJobEnqueueStatus.Enqueued, result.Status);
        return result.JobId!.Value;
    }

    /// <summary>Cria um job já convertido para entrega e o devolve à fila (Pending, sem lease).</summary>
    public async Task<Guid> EnqueueDeliveryAsync(
        PasswordRecoveryDeliveryPayload delivery,
        int userId,
        long sessionVersion = 0,
        string? rawJson = null)
    {
        var jobId = await EnqueueRequestAsync(delivery.Email);
        await using (var scope = Provider.CreateAsyncScope())
        {
            var jobs = scope.ServiceProvider.GetRequiredService<PasswordRecoveryJobRepository>();
            var reservation = Assert.Single(await jobs.ReserveBatchAsync(1));
            var plaintext = rawJson is null
                ? JsonSerializer.SerializeToUtf8Bytes(delivery, PayloadJson)
                : Encoding.UTF8.GetBytes(rawJson);
            Assert.True(await jobs.TryReplacePayloadAsync(
                reservation.Id,
                reservation.LeaseId,
                plaintext,
                RecoveryPayloadPurpose.Delivery,
                userId,
                sessionVersion,
                Clock.GetUtcNow().AddMinutes(15)));
        }

        await ExecuteAsync($"""
            UPDATE "PasswordRecoveryJobs" SET "Status" = 'Pending', "LeaseId" = NULL, "LeaseUntil" = NULL
            WHERE "Id" = '{jobId}';
            """);
        return jobId;
    }

    public async Task<int> AddUserAsync(string email)
    {
        var user = await Tests.Security.SecurityDatabase.AddUserAsync(_database, value =>
        {
            value.Email = email;
            value.VersaoSessao = 0;
        });
        return user.Id;
    }

    public Task SeedRecipientBucketAsync(string email, string nextEmissionSql)
    {
        return ExecuteWithKeyAsync($"""
            INSERT INTO "AuthenticationThrottleBuckets"
                ("Scope", "KeyHash", "WindowStartedAt", "WindowEndsAt", "Count", "NextAllowedAt", "NextEmissionAt")
            VALUES ('{AuthenticationProtectionCapacity.RecoveryRequestRecipient}', @key,
                    clock_timestamp(), clock_timestamp() + interval '1 hour', 1, NULL, {nextEmissionSql});
            """, RecipientKey(email));
    }

    public async Task<JobState> ReadJobAsync(Guid jobId)
    {
        await using var connection = new NpgsqlConnection(_database.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT "Status", "Attempts", "NextAttemptAt", length("PayloadCiphertext"), "LeaseId" IS NOT NULL,
                   "NextAttemptAt" > clock_timestamp()
            FROM "PasswordRecoveryJobs" WHERE "Id" = @id;
            """;
        command.Parameters.AddWithValue("id", jobId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return new JobState(
            reader.GetString(0),
            reader.GetInt32(1),
            reader.GetFieldValue<DateTimeOffset>(2),
            reader.GetInt32(3),
            reader.GetBoolean(4),
            reader.GetBoolean(5));
    }

    public Task<int> ExecuteAsync(string sql) => RepositoryDatabase.ExecuteAsync(_database, sql);

    public async ValueTask DisposeAsync() => await Provider.DisposeAsync();

    private static byte[] RecipientKey(string email) => Hash("recipient:" + email.ToLowerInvariant());

    private async Task ExecuteWithKeyAsync(string sql, byte[] key)
    {
        await using var connection = new NpgsqlConnection(_database.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("key", key);
        await command.ExecuteNonQueryAsync();
    }

    public sealed record JobState(
        string Status,
        int Attempts,
        DateTimeOffset NextAttemptAt,
        int CiphertextLength,
        bool HasLease,
        bool DeferredToFuture);

    private sealed class SyntheticKeyProvider : IRecoveryEncryptionKeyProvider
    {
        public string ActiveKeyId => "t004-worker-key";

        public byte[] CopyKey(string keyId) =>
            string.Equals(keyId, ActiveKeyId, StringComparison.Ordinal)
                ? (byte[])EncryptionKey.Clone()
                : throw new CryptographicException("Unknown synthetic key.");
    }
}

/// <summary>Serviço de credenciais roteirizado: emissão e validação vêm de funções do teste.</summary>
public sealed class ScriptedCredentialService : ICredentialService
{
    public Func<int, string, Task<PasswordResetDeliveryIssue?>>? Issue { get; set; }

    public Func<int, string, long, string, bool> IsCurrent { get; set; } = (_, _, _, _) => true;

    public Func<Task>? BeforeValidation { get; set; }

    public Task<PasswordResetDeliveryIssue?> IssuePasswordResetForDeliveryAsync(
        int userId,
        string expectedEmail,
        CancellationToken cancellationToken = default) =>
        Issue?.Invoke(userId, expectedEmail) ?? Task.FromResult<PasswordResetDeliveryIssue?>(null);

    public async Task<bool> IsPasswordResetCurrentAsync(
        int userId,
        string expectedEmail,
        long sessionVersion,
        string token,
        CancellationToken cancellationToken = default)
    {
        if (BeforeValidation is not null)
        {
            await BeforeValidation();
        }

        return IsCurrent(userId, expectedEmail, sessionVersion, token);
    }

    public Task<CredentialChangeResult> ChangePasswordAsync(
        int userId, string? currentPassword, string? newPassword, string? confirmation,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<PasswordResetRequestResult> RequestPasswordResetAsync(
        string? email, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<CredentialChangeResult> ResetPasswordAsync(
        string? email, string? token, string? newPassword, string? confirmation,
        bool allowLegacyTokenOnly = false, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

/// <summary>E-mail roteirizado: guarda destinatário e corpo, ou lança a falha configurada.</summary>
public sealed class ScriptedEmailService : IEmailService
{
    private readonly List<(string To, string Body)> _sent = [];

    public Func<CancellationToken, Exception?>? Failure { get; set; }

    public IReadOnlyList<(string To, string Body)> Sent
    {
        get
        {
            lock (_sent)
            {
                return _sent.ToArray();
            }
        }
    }

    public void EnviarEmail(string para, string assunto, string corpo) => throw new NotSupportedException();

    public Task EnviarEmailAsync(string para, string assunto, string corpo, CancellationToken cancellationToken = default)
    {
        var failure = Failure?.Invoke(cancellationToken);
        if (failure is not null)
        {
            return Task.FromException(failure);
        }

        lock (_sent)
        {
            _sent.Add((para, corpo));
        }

        return Task.CompletedTask;
    }
}
