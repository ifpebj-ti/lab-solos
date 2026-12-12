using Tests.Infrastructure;

namespace Tests.Startup;

/// <summary>
/// Banco que nunca é aberto: serve às validações de configuração que falham em
/// <c>Program.ConfigureServices</c>, antes de qualquer migração.
/// </summary>
internal sealed class UnusedDatabase : IPostgreSqlDatabaseFixture
{
    public string ConnectionString =>
        "Host=127.0.0.1;Port=1;Database=startup_unused;Username=startup_unused;Password=startup-unused-password";

    public Task RecreateEmptyDatabaseAsync() =>
        throw new InvalidOperationException("Startup configuration tests must not reach the database.");

    public Task<int> CountPublicTablesAsync() =>
        throw new InvalidOperationException("Startup configuration tests must not reach the database.");
}

/// <summary>
/// Coleção dos testes que sobem o <c>Program</c> inteiro sobre um PostgreSQL próprio.
/// Sem paralelismo: a observabilidade habilitada registra ouvintes do <c>ActivitySource</c> estático.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class StartupPostgreSqlGroup : ICollectionFixture<PostgreSqlContainerFixture>
{
    public const string Name = "Startup PostgreSQL";
}

internal static class StartupFactories
{
    public static IntegrationWebApplicationFactory WithConfiguration(
        IPostgreSqlDatabaseFixture database,
        IReadOnlyDictionary<string, string?> configuration,
        string environmentName = "IntegrationTesting") =>
        new(database, new IntegrationApplicationOptions
        {
            EnvironmentName = environmentName,
            Configuration = configuration
        });
}
