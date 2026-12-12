using System.Security.Cryptography;
using System.Text;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Tests.Infrastructure;

namespace Tests.Security;

/// <summary>
/// Contêiner PostgreSQL próprio dos testes de ramos de segurança. Roda sem paralelismo porque
/// os serviços cobertos registram telemetria em medidores estáticos observados por outros testes.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SecurityPostgreSqlGroup : ICollectionFixture<PostgreSqlContainerFixture>
{
    public const string Name = "Security PostgreSQL branches";
}

/// <summary>Banco migrado uma vez por contêiner e helpers de cenário compartilhados.</summary>
public static class SecurityDatabase
{
    private static readonly SemaphoreSlim MigrationGate = new(1, 1);
    private static readonly HashSet<string> MigratedConnections = new(StringComparer.Ordinal);

    public static async Task EnsureMigratedAsync(IPostgreSqlDatabaseFixture database)
    {
        await MigrationGate.WaitAsync();
        try
        {
            if (MigratedConnections.Contains(database.ConnectionString))
            {
                return;
            }

            await database.RecreateEmptyDatabaseAsync();
            await using var context = CreateContext(database);
            await context.Database.MigrateAsync();
            MigratedConnections.Add(database.ConnectionString);
        }
        finally
        {
            MigrationGate.Release();
        }
    }

    public static AppDbContext CreateContext(IPostgreSqlDatabaseFixture database) => new(
        new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);

    public static AppDbContext CreateUnreachableContext()
    {
        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = 1,
            Database = "synthetic_security_branch_test",
            Username = "synthetic",
            Password = "synthetic",
            Timeout = 1,
            CommandTimeout = 1
        };
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection.ConnectionString)
            .Options);
    }

    public static async Task ResetThrottleStateAsync(IPostgreSqlDatabaseFixture database)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM "AuthenticationThrottleBuckets";
            UPDATE "AuthenticationProtectionCapacity" SET "Allocated" = 0 WHERE "Scope" NOT LIKE 'policy:%';
            """;
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<int> ExecuteAsync(IPostgreSqlDatabaseFixture database, string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteNonQueryAsync();
    }

    public static async Task<object?> ScalarAsync(IPostgreSqlDatabaseFixture database, string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }

    public static async Task<Usuario> AddUserAsync(
        IPostgreSqlDatabaseFixture database,
        Action<Usuario>? configure = null)
    {
        var user = SecurityScenario.User();
        configure?.Invoke(user);
        await using var context = CreateContext(database);
        context.Usuarios.Add(user);
        await context.SaveChangesAsync();
        return user;
    }
}

/// <summary>Builders de cenário sem dados reais.</summary>
public static class SecurityScenario
{
    public static readonly DateTimeOffset Instant = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    public static Usuario User(string? email = null, NivelUsuario level = NivelUsuario.Comum) => new()
    {
        NomeCompleto = "Synthetic Security User",
        Email = email ?? $"security-{Guid.NewGuid():N}@example.test",
        SenhaHash = "old-hash",
        NivelUsuario = level,
        TipoUsuario = TipoUsuario.Comum,
        Status = StatusUsuario.Habilitado,
        ExigeTrocaSenha = true,
        VersaoSessao = 7
    };

    public static ThrottleKeyFactory KeyFactory(bool isSynthetic = false) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("T002 synthetic security branch key")), "Testing", isSynthetic);

    public static PostgresAuthenticationThrottle Throttle(
        AppDbContext context,
        TimeProvider clock,
        AuthenticationProtectionOptions? options = null) =>
        new(context, Options.Create(options ?? new AuthenticationProtectionOptions()),
            new TimeProviderAuthenticationThrottleClock(clock));

    public static byte[] Key(int seed) => SHA256.HashData(BitConverter.GetBytes(seed));

    public static string HashResetToken(string token) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Falhas de dependência que os serviços de segurança tratam como indisponibilidade.</summary>
    public static Exception InfrastructureFailure(string kind) => kind switch
    {
        "database" => new NpgsqlException("synthetic database failure"),
        "io" => new IOException("synthetic io failure"),
        "access" => new UnauthorizedAccessException("synthetic access failure"),
        "timeout" => new TimeoutException("synthetic timeout"),
        "crypto" => new CryptographicException("synthetic crypto failure"),
        "internal-cancel" => new OperationCanceledException("synthetic internal timeout"),
        "wrapped-timeout" => new InvalidOperationException("synthetic wrapper", new TimeoutException("inner")),
        "wrapped-database" => new InvalidOperationException("synthetic wrapper", new NpgsqlException("inner")),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    /// <summary>Cancela o token do chamador e devolve o cancelamento, puro ou embrulhado em outra falha.</summary>
    public static Exception CallerCancellation(CancellationTokenSource cancellation, bool wrapped)
    {
        cancellation.Cancel();
        var canceled = new OperationCanceledException(cancellation.Token);
        return wrapped ? new InvalidOperationException("synthetic wrapper", canceled) : canceled;
    }

    public static Type CallerCancellationType(bool wrapped) =>
        wrapped ? typeof(InvalidOperationException) : typeof(OperationCanceledException);
}

public sealed class SecurityTestSecretFileReader(byte[]? contents) : ISecretFileReader
{
    public SecurityTestSecretFileReader(string contents)
        : this(Encoding.UTF8.GetBytes(contents))
    {
    }

    public int ReadCount { get; private set; }

    public byte[] ReadAllBytes(string path)
    {
        ReadCount++;
        return contents?.ToArray()!;
    }
}

/// <summary>Contexto PostgreSQL que falha ao salvar, para exercitar os caminhos de falha de dependência.</summary>
public sealed class FailingSaveAppDbContext(DbContextOptions<AppDbContext> options, Func<Exception> failure)
    : AppDbContext(options)
{
    public bool Enabled { get; set; } = true;

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        Enabled ? throw failure() : base.SaveChangesAsync(cancellationToken);

    public static FailingSaveAppDbContext Create(IPostgreSqlDatabaseFixture database, Func<Exception> failure) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options, failure);
}
