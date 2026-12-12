using AutoMapper;
using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.DTOs.Emprestimos;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tests.Infrastructure;

namespace Tests.Controllers;

/// <summary>
/// Ramos de autorização das decisões de conta que só rodam dentro da transação de continuidade
/// administrativa, que exige PostgreSQL.
/// </summary>
[Collection(ControllerPostgreSqlGroup.Name)]
public sealed class UsuariosControllerContinuityBranchTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    private const int MissingAccountId = 987_654;

    public Task InitializeAsync() => ControllerDatabase.EnsureMigratedAsync(database);

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcessaoAdministrativaExigeAtorAdministradorHabilitado(bool actorExists)
    {
        var actorId = actorExists
            ? (await ControllerDatabase.AddAccountAsync(database, NivelUsuario.Mentor)).Id
            : MissingAccountId;
        var target = await ControllerDatabase.AddAccountAsync(database, NivelUsuario.Mentor);
        await using var context = ControllerDatabase.CreateContext(database);
        var controller = Controller(context, actorId);

        var result = await controller.ConcederPapelAdministrador(target.Id);

        Assert.IsType<ForbidResult>(result);
        Assert.Equal(NivelUsuario.Mentor, await LevelOfAsync(target.Id));
    }

    public static TheoryData<string> AtoresInaptosParaDecidir => new()
    {
        "inexistente",
        "desabilitado",
        "mentorado"
    };

    [Theory]
    [MemberData(nameof(AtoresInaptosParaDecidir))]
    public async Task DecisaoDeContaExigeAdministradorOuMentorHabilitado(string cenario)
    {
        var actorId = cenario switch
        {
            "inexistente" => MissingAccountId,
            "desabilitado" => (await ControllerDatabase.AddAccountAsync(
                database, NivelUsuario.Administrador, StatusUsuario.Desabilitado)).Id,
            _ => (await ControllerDatabase.AddAccountAsync(database, NivelUsuario.Mentorado)).Id
        };
        var pending = await ControllerDatabase.AddAccountAsync(database, NivelUsuario.Mentor, StatusUsuario.Pendente);
        await using var context = ControllerDatabase.CreateContext(database);
        var controller = Controller(context, actorId);

        var result = await controller.AdminAprovarUsuario(pending.Id);

        Assert.IsType<ForbidResult>(result);
        Assert.Equal(StatusUsuario.Pendente, await StatusOfAsync(pending.Id));
    }

    [Fact]
    public async Task MentorSemVinculoComOSolicitanteNaoEhAutorizadoADecidir()
    {
        var mentor = await ControllerDatabase.AddAccountAsync(database, NivelUsuario.Mentor);
        var pending = await ControllerDatabase.AddAccountAsync(database, NivelUsuario.Mentorado, StatusUsuario.Pendente);
        await using var context = ControllerDatabase.CreateContext(database);
        var userService = new Mock<IUsuarioService>(MockBehavior.Strict);
        userService.Setup(service => service.PodeDecidir(
                It.Is<Usuario>(actor => actor.Id == mentor.Id),
                It.Is<Usuario>(request => request.Id == pending.Id)))
            .Returns(false);
        var controller = Controller(context, mentor.Id, userService);

        var result = await controller.RejeitarUsuario(pending.Id, new AprovarDTO { AprovadorId = mentor.Id });

        Assert.Equal(
            "Você não tem permissão para processar este usuário dependente.",
            Assert.IsType<UnauthorizedObjectResult>(result).Value);
        Assert.Equal(StatusUsuario.Pendente, await StatusOfAsync(pending.Id));
    }

    [Fact]
    public async Task AdministradorRecebeBadRequestQuandoASolicitacaoNaoEhElegivel()
    {
        var admin = await ControllerDatabase.AddAccountAsync(database, NivelUsuario.Administrador);
        var pending = await ControllerDatabase.AddAccountAsync(database, NivelUsuario.Mentor, StatusUsuario.Pendente);
        await using var context = ControllerDatabase.CreateContext(database);
        var userService = new Mock<IUsuarioService>(MockBehavior.Strict);
        userService.Setup(service => service.PodeDecidir(It.IsAny<Usuario>(), It.IsAny<Usuario>())).Returns(false);
        var controller = Controller(context, admin.Id, userService);

        var result = await controller.AdminRejeitarUsuario(pending.Id, new AprovarDTO { AprovadorId = admin.Id });

        Assert.Equal(
            "Este usuário não está elegível para decisão.",
            Assert.IsType<BadRequestObjectResult>(result).Value);
        Assert.Equal(StatusUsuario.Pendente, await StatusOfAsync(pending.Id));
    }

    [Fact]
    public async Task DecisaoSemAuditoriaObrigatoriaConfiguradaFalhaFechadoSemGravar()
    {
        var admin = await ControllerDatabase.AddAccountAsync(database, NivelUsuario.Administrador);
        var pending = await ControllerDatabase.AddAccountAsync(database, NivelUsuario.Mentor, StatusUsuario.Pendente);
        await using var context = ControllerDatabase.CreateContext(database);
        var userService = new Mock<IUsuarioService>(MockBehavior.Strict);
        userService.Setup(service => service.PodeDecidir(It.IsAny<Usuario>(), It.IsAny<Usuario>())).Returns(true);
        var controller = Controller(context, admin.Id, userService);

        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.AdminAprovarUsuario(pending.Id));

        Assert.Equal(StatusUsuario.Pendente, await StatusOfAsync(pending.Id));
    }

    [Fact]
    public async Task ExclusaoDeContaInexistenteRetornaNotFound()
    {
        var admin = await ControllerDatabase.AddAccountAsync(database, NivelUsuario.Administrador);
        await using var context = ControllerDatabase.CreateContext(database);
        var controller = Controller(context, admin.Id);

        var result = await controller.Delete(MissingAccountId);

        Assert.IsType<NotFoundResult>(result);
    }

    private static UsuariosController Controller(
        AppDbContext context,
        int actorId,
        Mock<IUsuarioService>? userService = null) =>
        new(
            NullLogger<UsuariosController>.Instance,
            Mock.Of<IUtilitiesService>(),
            new UnitOfWork(context),
            Mock.Of<IMapper>(),
            (userService ?? new Mock<IUsuarioService>(MockBehavior.Strict)).Object,
            Mock.Of<INotificacaoService>(),
            adminContinuityGuard: new AdminContinuityGuard(context))
        {
            ControllerContext = ControllerTestSupport.ContextWithProblemDetails(
                ControllerTestSupport.Principal(actorId.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        };

    private async Task<NivelUsuario> LevelOfAsync(int id)
    {
        await using var context = ControllerDatabase.CreateContext(database);
        return await context.Usuarios.AsNoTracking().Where(user => user.Id == id)
            .Select(user => user.NivelUsuario).SingleAsync();
    }

    private async Task<StatusUsuario> StatusOfAsync(int id)
    {
        await using var context = ControllerDatabase.CreateContext(database);
        return await context.Usuarios.AsNoTracking().Where(user => user.Id == id)
            .Select(user => user.Status).SingleAsync();
    }
}
