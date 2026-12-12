using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using Tests.Infrastructure;
using Tests.Security;

namespace Tests.Controllers;

/// <summary>
/// Contêiner PostgreSQL próprio dos testes de ramos dos controllers que dependem de recursos exclusivos
/// do PostgreSQL (guarda de continuidade administrativa e limitador de autenticação). Roda sem
/// paralelismo porque o login registra telemetria em medidores estáticos observados por outros testes.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ControllerPostgreSqlGroup : ICollectionFixture<PostgreSqlContainerFixture>
{
    public const string Name = "Controller PostgreSQL branches";
}

internal static class ControllerDatabase
{
    public static Task EnsureMigratedAsync(IPostgreSqlDatabaseFixture database) =>
        SecurityDatabase.EnsureMigratedAsync(database);

    public static AppDbContext CreateContext(IPostgreSqlDatabaseFixture database) =>
        SecurityDatabase.CreateContext(database);

    public static async Task<Usuario> AddAccountAsync(
        IPostgreSqlDatabaseFixture database,
        NivelUsuario level,
        StatusUsuario status = StatusUsuario.Habilitado,
        int? responsibleId = null)
    {
        await using var context = CreateContext(database);
        var account = new Academico
        {
            NomeCompleto = $"Conta sintética {level}",
            Email = $"controller-{Guid.NewGuid():N}@example.test",
            SenhaHash = "synthetic-hash",
            NivelUsuario = level,
            TipoUsuario = level == NivelUsuario.Administrador ? TipoUsuario.Administrador : TipoUsuario.Academico,
            Status = status,
            ResponsavelId = responsibleId,
            Instituicao = "IFPE"
        };
        context.Usuarios.Add(account);
        await context.SaveChangesAsync();
        return account;
    }
}
