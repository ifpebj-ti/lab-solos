using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Tests.Repositories;

/// <summary>
/// Ramos do repositório de notificações que retornam antes de qualquer atualização em lote
/// (ExecuteUpdate), por isso o banco em memória basta.
/// </summary>
public sealed class NotificacaoRepositoryBranchTests
{
    private static readonly int[] EnabledUsers = [3, 5];
    private static readonly int[] EnabledMentors = [5];
    private static readonly int[] ExplicitUser = [3];
    private static readonly int[] StockAlertsNewestFirst = [2, 1];
    private static readonly int[] UnreadStockAlerts = [2];

    private static readonly DateTime Moment = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task WithoutUserOrLevelEveryEnabledUserIsARecipientInIdOrder()
    {
        await using var context = CreateContext();
        context.Usuarios.AddRange(
            User(5, NivelUsuario.Mentor, StatusUsuario.Habilitado),
            User(3, NivelUsuario.Administrador, StatusUsuario.Habilitado),
            User(4, NivelUsuario.Mentorado, StatusUsuario.Desabilitado));
        await context.SaveChangesAsync();
        var repository = new NotificacaoRepository(context);

        Assert.Equal(EnabledUsers, await repository.ObterDestinatariosHabilitadosAsync(null, null));
        Assert.Equal(EnabledMentors, await repository.ObterDestinatariosHabilitadosAsync(null, NivelUsuario.Mentor));
        Assert.Equal(ExplicitUser, await repository.ObterDestinatariosHabilitadosAsync(3, NivelUsuario.Mentor));
        Assert.Empty(await repository.ObterDestinatariosHabilitadosAsync(4, null));
    }

    [Fact]
    public async Task LogicalDeletionReportsMissingOrAlreadyDeletedNotifications()
    {
        await using var context = CreateContext();
        context.Notificacoes.AddRange(
            Notification(1, TipoNotificacao.Geral, lida: false),
            Notification(2, TipoNotificacao.Geral, lida: false, deletedAt: Moment));
        await context.SaveChangesAsync();
        var repository = new NotificacaoRepository(context);

        Assert.False(await repository.ExcluirLogicamenteAsync(99, Moment));
        Assert.False(await repository.ExcluirLogicamenteAsync(2, Moment));
        Assert.True(await repository.ExcluirLogicamenteAsync(1, DateTime.SpecifyKind(Moment, DateTimeKind.Unspecified)));

        var deleted = await context.Notificacoes.SingleAsync(item => item.Id == 1);
        Assert.Equal(DateTimeKind.Utc, deleted.ExcluidaEmUtc!.Value.Kind);
    }

    [Fact]
    public async Task MarkingAsReadWithoutARecipientRowChangesNothing()
    {
        await using var context = CreateContext();
        var notification = Notification(1, TipoNotificacao.Geral, lida: false);
        notification.Destinatarios.Add(new NotificacaoLeitura { UsuarioId = 7 });
        context.Notificacoes.Add(notification);
        await context.SaveChangesAsync();
        var repository = new NotificacaoRepository(context);

        Assert.False(await repository.MarcarComoLidaAsync(1, 8, Moment));
        Assert.False(await repository.MarcarComoLidaAsync(2, 7, Moment));
        Assert.Equal(0, await repository.MarcarVariasComoLidaAsync([], 7, Moment));
        Assert.False((await context.Set<NotificacaoLeitura>().SingleAsync()).Lida);
    }

    [Fact]
    public async Task TypeQueryCanBeLimitedToUnreadAndAlwaysSkipsDeletedNotifications()
    {
        await using var context = CreateContext();
        context.Notificacoes.AddRange(
            Notification(1, TipoNotificacao.EstoqueBaixo, lida: true, createdAt: Moment.AddHours(-2)),
            Notification(2, TipoNotificacao.EstoqueBaixo, lida: false, createdAt: Moment.AddHours(-1)),
            Notification(3, TipoNotificacao.EstoqueBaixo, lida: false, deletedAt: Moment),
            Notification(4, TipoNotificacao.Geral, lida: false));
        await context.SaveChangesAsync();
        var repository = new NotificacaoRepository(context);

        Assert.Equal(StockAlertsNewestFirst, (await repository.ObterPorTipoAsync(TipoNotificacao.EstoqueBaixo)).Select(item => item.Id));
        Assert.Equal(UnreadStockAlerts, (await repository.ObterPorTipoAsync(TipoNotificacao.EstoqueBaixo, apenasNaoLidas: true)).Select(item => item.Id));
    }

    private static AppDbContext CreateContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase($"notificacao-repository-{Guid.NewGuid():N}")
        .Options);

    private static Usuario User(int id, NivelUsuario level, StatusUsuario status) => new()
    {
        Id = id,
        NomeCompleto = $"Usuário sintético {id}",
        Email = $"user{id}@example.test",
        SenhaHash = "synthetic",
        TipoUsuario = TipoUsuario.Comum,
        NivelUsuario = level,
        Status = status
    };

    private static Notificacao Notification(
        int id,
        TipoNotificacao type,
        bool lida,
        DateTime? deletedAt = null,
        DateTime? createdAt = null) => new()
    {
        Id = id,
        Titulo = $"Notificação {id}",
        Mensagem = "Mensagem sintética",
        Tipo = type,
        Lida = lida,
        DataCriacao = createdAt ?? Moment,
        ExcluidaEmUtc = deletedAt
    };
}
