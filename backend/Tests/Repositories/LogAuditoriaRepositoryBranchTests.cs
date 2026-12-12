using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.DTOs.Auditoria;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Tests.Repositories;

/// <summary>
/// Filtros opcionais e guardas de reclassificação do repositório de auditoria que não dependem do
/// provedor (a violação de unicidade da revisão é coberta pelos testes PostgreSQL de auditoria).
/// </summary>
public sealed class LogAuditoriaRepositoryBranchTests
{
    private static readonly int[] OnlyFirstLog = [1];

    private static readonly DateTime Moment = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task SuspiciousIpAndResourceFiltersNarrowTheResultTogether()
    {
        await using var context = CreateContext();
        context.LogsAuditoria.AddRange(
            Log(1, suspicious: true, ip: "203.0.113.10", resource: "Produtos"),
            Log(2, suspicious: false, ip: "203.0.113.10", resource: "Produtos"),
            Log(3, suspicious: true, ip: "198.51.100.7", resource: "Produtos"),
            Log(4, suspicious: true, ip: "203.0.113.10", resource: "Usuarios"));
        await context.SaveChangesAsync();
        var repository = new LogAuditoriaRepository(context);

        var filtered = new FiltroAuditoriaDTO { ApenasSuspeitas = true, EnderecoIP = "203.0.113", Recurso = "Prod" };
        Assert.Equal(OnlyFirstLog, (await repository.ObterLogsFiltradosAsync(filtered)).Select(log => log.Id));
        Assert.Equal(1, await repository.ObterTotalLogsFiltradosAsync(filtered));

        var unrestricted = new FiltroAuditoriaDTO { ApenasSuspeitas = false, EnderecoIP = string.Empty, Recurso = string.Empty };
        Assert.Equal(4, await repository.ObterTotalLogsFiltradosAsync(unrestricted));
    }

    [Fact]
    public async Task ReclassifyingAMissingLogReturnsNullWithoutWriting()
    {
        await using var context = CreateContext();
        var repository = new LogAuditoriaRepository(context);

        Assert.Null(await repository.ReclassificarAsync(404, 1, 0, true, "Justificativa sintética", Moment));

        Assert.Empty(await context.Set<AuditClassificationRevision>().ToListAsync());
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task ReclassifyingWithStaleRevisionOrUnchangedClassificationIsAConcurrencyConflict(
        int expectedRevision,
        bool resultingSuspicion)
    {
        await using var context = CreateContext();
        context.LogsAuditoria.Add(Log(1, suspicious: false, ip: "203.0.113.10", resource: "Produtos"));
        await context.SaveChangesAsync();
        var repository = new LogAuditoriaRepository(context);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repository.ReclassificarAsync(
            1, 1, expectedRevision, resultingSuspicion, "Justificativa sintética", Moment));
    }

    private static AppDbContext CreateContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase($"log-auditoria-branches-{Guid.NewGuid():N}")
        .Options);

    private static LogAuditoria Log(int id, bool suspicious, string ip, string resource) => new()
    {
        Id = id,
        DataHora = Moment.AddMinutes(id),
        TipoAcao = TipoAcaoAuditoria.Outro,
        NivelRisco = NivelRiscoAuditoria.Baixo,
        Acao = "Consulta",
        Recurso = resource,
        EnderecoIP = ip,
        Suspeita = suspicious
    };
}
