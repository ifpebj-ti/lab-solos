using System.Linq.Expressions;
using AutoMapper;
using LabSolos_Server_DotNet8.DTOs.Auditoria;
using LabSolos_Server_DotNet8.DTOs.Notificacoes;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tests.Security;

namespace Tests.Services;

/// <summary>Validação de destino, transação de auditoria e propagação de falhas do serviço de notificações.</summary>
public sealed class NotificacaoServiceBranchTests
{
    private static readonly int[] AdministratorRecipients = [3, 4];

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    public static TheoryData<string> InvalidContents() => new()
    {
        "undefined-type", "empty-title", "long-title", "blank-message", "long-message"
    };

    [Theory]
    [MemberData(nameof(InvalidContents))]
    public async Task InvalidContentIsRejectedBeforeAnyRecipientLookup(string scenario)
    {
        var fixture = new Fixture();
        var request = Valid();
        switch (scenario)
        {
            case "undefined-type": request.Tipo = (TipoNotificacao)999; break;
            case "empty-title": request.Titulo = " "; break;
            case "long-title": request.Titulo = new string('t', 256); break;
            case "blank-message": request.Mensagem = ""; break;
            case "long-message": request.Mensagem = new string('m', 2001); break;
        }

        var error = await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.CriarNotificacaoAsync(request));

        Assert.IsNotType<NotificationRecipientNotEligibleException>(error);
        fixture.Notifications.Verify(repository => repository.ObterDestinatariosHabilitadosAsync(
            It.IsAny<int?>(), It.IsAny<NivelUsuario?>()), Times.Never);
    }

    [Fact]
    public async Task IndividualAndLevelAudienceTogetherAreNotEligible()
    {
        var fixture = new Fixture();
        var request = Valid();
        request.UsuarioId = 5;
        request.NivelUsuarioDestino = NivelUsuario.Mentor;

        await Assert.ThrowsAsync<NotificationRecipientNotEligibleException>(() => fixture.Service.CriarNotificacaoAsync(request));
    }

    [Fact]
    public async Task AdministrativeTypeForNonAdministrativeLevelIsNotEligible()
    {
        var fixture = new Fixture();
        var request = Valid();
        request.Tipo = TipoNotificacao.EstoqueBaixo;
        request.NivelUsuarioDestino = NivelUsuario.Mentor;

        await Assert.ThrowsAsync<NotificationRecipientNotEligibleException>(() => fixture.Service.CriarNotificacaoAsync(request));
    }

    [Fact]
    public async Task AdministrativeTypeForAdministratorsResolvesTheAdministratorAudience()
    {
        var fixture = new Fixture();
        fixture.Recipients(null, NivelUsuario.Administrador, 3, 4);
        var request = Valid();
        request.Tipo = TipoNotificacao.SolicitacaoCadastro;
        request.NivelUsuarioDestino = NivelUsuario.Administrador;

        Assert.NotNull(await fixture.Service.CriarNotificacaoAsync(request));

        Assert.Equal(AdministratorRecipients, fixture.Created.Single().Destinatarios.Select(read => read.UsuarioId));
    }

    [Fact]
    public async Task ExplicitLevelAudienceIsUsedForGeneralNotifications()
    {
        var fixture = new Fixture();
        fixture.Recipients(null, NivelUsuario.Mentor, 8);
        var request = Valid();
        request.NivelUsuarioDestino = NivelUsuario.Mentor;

        Assert.NotNull(await fixture.Service.CriarNotificacaoAsync(request));

        Assert.Equal(8, fixture.Created.Single().Destinatarios.Single().UsuarioId);
    }

    [Fact]
    public async Task WithMandatoryAuditTheEmissionAndAuditCommitInsideOneTransaction()
    {
        var audit = new Mock<IAuditoriaService>();
        CreateLogAuditoriaDTO? recorded = null;
        audit.Setup(service => service.RegistrarEventoObrigatorioAsync(It.IsAny<CreateLogAuditoriaDTO>()))
            .Callback<CreateLogAuditoriaDTO>(log => recorded = log)
            .Returns(Task.CompletedTask);
        var fixture = new Fixture(audit.Object);
        fixture.Recipients(null, null, 11);

        Assert.NotNull(await fixture.Service.CriarNotificacaoAsync(Valid()));

        fixture.UnitOfWork.Verify(unitOfWork => unitOfWork.CommitAsync(), Times.Exactly(2));
        fixture.Transaction.Verify(transaction => transaction.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        fixture.Transaction.Verify(transaction => transaction.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        fixture.Transaction.Verify(transaction => transaction.DisposeAsync(), Times.Once);
        Assert.NotNull(recorded);
        Assert.Equal(CodigoEventoAuditoria.EmissaoNotificacao, recorded!.CodigoEvento);
        Assert.Equal(OrigemConfiavelAuditoria.ProcessoAutorizado, recorded.OrigemConfiavel);
        Assert.Equal("lab-solos-notification-service", recorded.IdentidadeProcesso);
    }

    [Fact]
    public async Task ManualEmissionWithAuditRecordsTheAdministratorWithoutProcessIdentity()
    {
        var audit = new Mock<IAuditoriaService>();
        CreateLogAuditoriaDTO? recorded = null;
        audit.Setup(service => service.RegistrarEventoObrigatorioAsync(It.IsAny<CreateLogAuditoriaDTO>()))
            .Callback<CreateLogAuditoriaDTO>(log => recorded = log)
            .Returns(Task.CompletedTask);
        var fixture = new Fixture(audit.Object);
        fixture.Administrator(42);
        fixture.Recipients(null, null, 11);

        Assert.NotNull(await fixture.Service.CriarNotificacaoManualAsync(Valid(), 42));

        Assert.Equal(OrigemConfiavelAuditoria.UsuarioAutenticado, recorded!.OrigemConfiavel);
        Assert.Equal(42, recorded.UsuarioId);
        Assert.Null(recorded.IdentidadeProcesso);
    }

    [Fact]
    public async Task AuditFailureRollsBackTheFallbackTransactionAndPropagates()
    {
        var audit = new Mock<IAuditoriaService>();
        audit.Setup(service => service.RegistrarEventoObrigatorioAsync(It.IsAny<CreateLogAuditoriaDTO>()))
            .ThrowsAsync(new DbUpdateException("synthetic audit failure"));
        var fixture = new Fixture(audit.Object);
        fixture.Recipients(null, null, 11);

        await Assert.ThrowsAsync<DbUpdateException>(() => fixture.Service.CriarNotificacaoAsync(Valid()));

        fixture.Transaction.Verify(transaction => transaction.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        fixture.Transaction.Verify(transaction => transaction.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        fixture.Transaction.Verify(transaction => transaction.DisposeAsync(), Times.Once);
    }

    [Fact]
    public async Task PersistenceFailureWithoutAuditPropagatesWithoutTransaction()
    {
        var fixture = new Fixture();
        fixture.Recipients(null, null, 11);
        fixture.UnitOfWork.Setup(unitOfWork => unitOfWork.CommitAsync())
            .ThrowsAsync(new DbUpdateException("synthetic save failure"));

        await Assert.ThrowsAsync<DbUpdateException>(() => fixture.Service.CriarNotificacaoAsync(Valid()));

        fixture.UnitOfWork.Verify(unitOfWork => unitOfWork.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ManualEmissionWithoutRecipientsIsRejectedEvenWithoutQuota()
    {
        var fixture = new Fixture();
        fixture.Administrator(42);
        fixture.Recipients(null, null);

        await Assert.ThrowsAsync<NotificationRecipientNotEligibleException>(() =>
            fixture.Service.CriarNotificacaoManualAsync(Valid(), 42));
    }

    [Theory]
    [InlineData(StatusUsuario.Desabilitado, TipoUsuario.Administrador, NivelUsuario.Administrador)]
    [InlineData(StatusUsuario.Habilitado, TipoUsuario.Academico, NivelUsuario.Administrador)]
    [InlineData(StatusUsuario.Habilitado, TipoUsuario.Administrador, NivelUsuario.Mentor)]
    public async Task ManualEmissionRejectsActorsThatAreNotActiveAdministrators(
        StatusUsuario status,
        TipoUsuario type,
        NivelUsuario level)
    {
        var fixture = new Fixture();
        fixture.Administrator(42, status, type, level);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            fixture.Service.CriarNotificacaoManualAsync(Valid(), 42));
    }

    [Fact]
    public async Task QuotaPolicyWithoutMandatoryAuditMakesEmissionUnavailable()
    {
        await using var context = new LabSolos_Server_DotNet8.Data.Context.AppDbContext(
            new DbContextOptionsBuilder<LabSolos_Server_DotNet8.Data.Context.AppDbContext>()
                .UseInMemoryDatabase($"notification-quota-{Guid.NewGuid():N}")
                .Options);
        var policy = new NotificationQuotaPolicy(
            SecurityScenario.Throttle(context, TimeProvider.System),
            SecurityScenario.KeyFactory());
        var fixture = new Fixture(quotaPolicy: policy);
        fixture.Administrator(42);

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.CriarNotificacaoAsync(Valid()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.CriarNotificacaoManualAsync(Valid(), 42));
        fixture.Notifications.Verify(repository => repository.ObterDestinatariosHabilitadosAsync(
            It.IsAny<int?>(), It.IsAny<NivelUsuario?>()), Times.Never);
    }

    [Fact]
    public async Task AutomaticGenerationSkipsProductsNotifiedInTheLastDay()
    {
        var fixture = new Fixture();
        var lowStock = new Produto { Id = 7, NomeProduto = "Baixo", Quantidade = 1, QuantidadeMinima = 5, Status = StatusProduto.Disponivel };
        var expiring = new Produto
        {
            Id = 8, NomeProduto = "Vencendo", Quantidade = 5, QuantidadeMinima = 1, Status = StatusProduto.Disponivel,
            DataValidade = Now.UtcDateTime.AddDays(3)
        };
        fixture.Products.SetupSequence(repository => repository.ObterTodosAsync(It.IsAny<Expression<Func<Produto, bool>>>(), null))
            .ReturnsAsync([lowStock])
            .ReturnsAsync([expiring]);
        fixture.Notifications.Setup(repository => repository.ObterPorTipoAsync(It.IsAny<TipoNotificacao>(), false))
            .ReturnsAsync([
                new Notificacao { ReferenciaId = 7, DataCriacao = Now.UtcDateTime.AddHours(-2), Titulo = "t", Mensagem = "m" },
                new Notificacao { ReferenciaId = 8, DataCriacao = Now.UtcDateTime.AddHours(-3), Titulo = "t", Mensagem = "m" }
            ]);

        await fixture.Service.GerarNotificacoesAutomaticasAsync();

        Assert.Empty(fixture.Created);
    }

    [Fact]
    public async Task AutomaticGenerationFailurePropagates()
    {
        var fixture = new Fixture();
        fixture.Products.Setup(repository => repository.ObterTodosAsync(It.IsAny<Expression<Func<Produto, bool>>>(), null))
            .ThrowsAsync(new TimeoutException("synthetic"));

        await Assert.ThrowsAsync<TimeoutException>(() => fixture.Service.GerarNotificacoesAutomaticasAsync());
    }

    [Fact]
    public async Task OverdueLoanLookupFailurePropagates()
    {
        var fixture = new Fixture();
        fixture.Loans.Setup(repository => repository.ObterTodosAsync(
                It.IsAny<Expression<Func<Emprestimo, bool>>>(),
                It.IsAny<Func<IQueryable<Emprestimo>, IQueryable<Emprestimo>>?>()))
            .ThrowsAsync(new TimeoutException("synthetic"));

        await Assert.ThrowsAsync<TimeoutException>(() => fixture.Service.VerificarEmprestimosVencidosAsync());
    }

    [Fact]
    public async Task OverdueLoanNotificationFailurePropagates()
    {
        var fixture = new Fixture();
        var borrower = new Usuario
        {
            Id = 5, NomeCompleto = "Solicitante", Email = "borrower@example.test", SenhaHash = "hash"
        };
        fixture.Loans.Setup(repository => repository.ObterTodosAsync(
                It.IsAny<Expression<Func<Emprestimo, bool>>>(),
                It.IsAny<Func<IQueryable<Emprestimo>, IQueryable<Emprestimo>>?>()))
            .ReturnsAsync([new Emprestimo
            {
                Id = 70, Status = StatusEmprestimo.Aprovado, DataRealizacao = Now.UtcDateTime.AddDays(-9), SolicitanteId = 5, Solicitante = borrower,
                DataPrevistaDevolucao = Now.UtcDateTime.AddDays(-2), Produtos = []
            }]);
        fixture.Notifications.Setup(repository => repository.ObterTodosAsync(
                It.IsAny<Expression<Func<Notificacao, bool>>>(),
                It.IsAny<Func<IQueryable<Notificacao>, IQueryable<Notificacao>>?>()))
            .ThrowsAsync(new TimeoutException("synthetic"));

        await Assert.ThrowsAsync<TimeoutException>(() => fixture.Service.VerificarEmprestimosVencidosAsync());
    }

    private static CreateNotificacaoDTO Valid() => new()
    {
        Titulo = "Aviso sintético",
        Mensagem = "Mensagem sintética",
        Tipo = TipoNotificacao.Sistema
    };

    private sealed class Fixture
    {
        public Fixture(IAuditoriaService? audit = null, NotificationQuotaPolicy? quotaPolicy = null)
        {
            var mapper = new Mock<IMapper>();
            mapper.Setup(instance => instance.Map<Notificacao>(It.IsAny<CreateNotificacaoDTO>()))
                .Returns((CreateNotificacaoDTO dto) => new Notificacao
                {
                    Titulo = dto.Titulo,
                    Mensagem = dto.Mensagem,
                    Tipo = dto.Tipo,
                    UsuarioId = dto.UsuarioId,
                    ReferenciaId = dto.ReferenciaId,
                    TipoReferencia = dto.TipoReferencia
                });
            mapper.Setup(instance => instance.Map<NotificacaoDTO>(It.IsAny<Notificacao>())).Returns(new NotificacaoDTO());
            UnitOfWork.SetupGet(unitOfWork => unitOfWork.NotificacaoRepository).Returns(Notifications.Object);
            UnitOfWork.SetupGet(unitOfWork => unitOfWork.UsuarioRepository).Returns(Users.Object);
            UnitOfWork.SetupGet(unitOfWork => unitOfWork.ProdutoRepository).Returns(Products.Object);
            UnitOfWork.SetupGet(unitOfWork => unitOfWork.EmprestimoRepository).Returns(Loans.Object);
            UnitOfWork.Setup(unitOfWork => unitOfWork.CommitAsync()).Returns(Task.CompletedTask);
            UnitOfWork.Setup(unitOfWork => unitOfWork.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Transaction.Object);
            Transaction.Setup(transaction => transaction.DisposeAsync()).Returns(ValueTask.CompletedTask);
            Notifications.Setup(repository => repository.Criar(It.IsAny<Notificacao>()))
                .Callback<Notificacao>(Created.Add)
                .Returns((Notificacao notification) => notification);
            Service = new NotificacaoService(
                UnitOfWork.Object,
                mapper.Object,
                NullLogger<NotificacaoService>.Instance,
                new FixedClock(Now),
                audit,
                quotaPolicy);
        }

        public Mock<IUnitOfWork> UnitOfWork { get; } = new();

        public Mock<IDbContextTransaction> Transaction { get; } = new();

        public Mock<INotificacaoRepository> Notifications { get; } = new();

        public Mock<IRepository<Usuario>> Users { get; } = new();

        public Mock<IRepository<Produto>> Products { get; } = new();

        public Mock<IRepository<Emprestimo>> Loans { get; } = new();

        public List<Notificacao> Created { get; } = [];

        public NotificacaoService Service { get; }

        public void Recipients(int? userId, NivelUsuario? level, params int[] ids) =>
            Notifications.Setup(repository => repository.ObterDestinatariosHabilitadosAsync(userId, level)).ReturnsAsync(ids);

        public void Administrator(
            int id,
            StatusUsuario status = StatusUsuario.Habilitado,
            TipoUsuario type = TipoUsuario.Administrador,
            NivelUsuario level = NivelUsuario.Administrador) =>
            Users.Setup(repository => repository.ObterAsync(It.IsAny<Expression<Func<Usuario, bool>>>(), null))
                .ReturnsAsync(new Usuario
                {
                    Id = id, NomeCompleto = "Administrador sintético", Email = "admin@example.test", SenhaHash = "hash",
                    Status = status, TipoUsuario = type, NivelUsuario = level
                });
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
