using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using Npgsql;
using Tests.Infrastructure;
using Tests.Security;

namespace Tests.Repositories;

/// <summary>
/// Contêiner PostgreSQL próprio dos testes de repositórios e do worker de recuperação da T004.
/// Os testes de uma coleção rodam em série, então cada um pode limpar as tabelas que usa.
/// </summary>
[CollectionDefinition(Name)]
public sealed class RepositoryPostgreSqlGroup : ICollectionFixture<PostgreSqlContainerFixture>
{
    public const string Name = "Repository PostgreSQL branches";
}

/// <summary>Banco migrado uma vez por contêiner (reaproveita o helper da T002) e limpeza por teste.</summary>
public static class RepositoryDatabase
{
    public static async Task ResetAsync(IPostgreSqlDatabaseFixture database)
    {
        await SecurityDatabase.EnsureMigratedAsync(database);
        await SecurityDatabase.ExecuteAsync(database, """
            DELETE FROM "PasswordRecoveryJobs";
            DELETE FROM "AuthenticationThrottleBuckets";
            UPDATE "AuthenticationProtectionCapacity" SET "Allocated" = 0 WHERE "Scope" NOT LIKE 'policy:%';
            TRUNCATE "Produtos" RESTART IDENTITY CASCADE;
            """);
    }

    public static AppDbContext CreateContext(IPostgreSqlDatabaseFixture database) =>
        SecurityDatabase.CreateContext(database);

    public static Task<int> ExecuteAsync(IPostgreSqlDatabaseFixture database, string sql) =>
        SecurityDatabase.ExecuteAsync(database, sql);

    public static Task<object?> ScalarAsync(IPostgreSqlDatabaseFixture database, string sql) =>
        SecurityDatabase.ScalarAsync(database, sql);

    public static async Task<int> AddProductAsync(
        IPostgreSqlDatabaseFixture database,
        string name,
        Action<Produto>? configure = null)
    {
        var product = new Produto
        {
            NomeProduto = name,
            Tipo = TipoProduto.Outro,
            Quantidade = 10,
            QuantidadeMinima = 1,
            Status = StatusProduto.Disponivel,
            UltimaModificacao = DateTime.UtcNow
        };
        configure?.Invoke(product);
        await using var context = CreateContext(database);
        context.Produtos.Add(product);
        await context.SaveChangesAsync();
        return product.Id;
    }

    /// <summary>Tenta bloquear a linha por outra conexão, sem esperar; devolve o SqlState do erro.</summary>
    public static async Task<string?> TryLockProductFromAnotherConnectionAsync(
        IPostgreSqlDatabaseFixture database,
        int productId)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM \"Produtos\" WHERE \"Id\" = @id FOR UPDATE NOWAIT;";
        command.Parameters.AddWithValue("id", productId);
        try
        {
            await command.ExecuteScalarAsync();
            return null;
        }
        catch (PostgresException exception)
        {
            return exception.SqlState;
        }
    }
}
