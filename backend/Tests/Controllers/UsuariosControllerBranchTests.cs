using System.IdentityModel.Tokens.Jwt;
using System.Linq.Expressions;
using System.Security.Claims;
using AutoMapper;
using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.DTOs.Emprestimos;
using LabSolos_Server_DotNet8.DTOs.Usuarios;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.JsonPatch;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Tests.Controllers;

public sealed class UsuariosControllerBranchTests
{
    public static TheoryData<string> MissingConstructorDependencies => new()
    {
        "logger",
        "uow",
        "mapper",
        "usuarioService",
        "notificacaoService"
    };

    [Theory]
    [MemberData(nameof(MissingConstructorDependencies))]
    public void ConstructorRejectsMissingRequiredDependency(string parameterName)
    {
        var exception = Assert.Throws<ArgumentNullException>(() => new UsuariosController(
            parameterName == "logger" ? null! : NullLogger<UsuariosController>.Instance,
            Mock.Of<IUtilitiesService>(),
            parameterName == "uow" ? null! : Mock.Of<IUnitOfWork>(),
            parameterName == "mapper" ? null! : Mock.Of<IMapper>(),
            parameterName == "usuarioService" ? null! : Mock.Of<IUsuarioService>(),
            parameterName == "notificacaoService" ? null! : Mock.Of<INotificacaoService>()));

        Assert.Equal(parameterName, exception.ParamName);
    }

    [Fact]
    public async Task ObterPeloIdInvisivelRetornaProblemaNotFound()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("9", NivelUsuario.Mentorado));
        harness.SetupSingleUser(null);

        var result = await harness.Controller.ObterPeloId(10);

        AssertResourceNotFound(result);
    }

    [Theory]
    [InlineData(TipoUsuario.Administrador, typeof(AdministradorDTO))]
    [InlineData(TipoUsuario.Academico, typeof(AcademicoDTO))]
    [InlineData(TipoUsuario.Comum, typeof(UsuarioDTO))]
    public async Task ObterPeloIdProjetaConformeOTipoDoUsuario(TipoUsuario tipo, Type expectedDto)
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("1", NivelUsuario.Administrador));
        var user = User(1, NivelUsuario.Administrador, tipo);
        harness.SetupSingleUser(user);
        // Moq casa argumentos genéricos por atribuição: a configuração mais geral vem primeiro.
        harness.Mapper.Setup(mapper => mapper.Map<UsuarioDTO>(user)).Returns(new UsuarioDTO
        {
            NomeCompleto = user.NomeCompleto,
            Email = user.Email
        });
        harness.Mapper.Setup(mapper => mapper.Map<AdministradorDTO>(user)).Returns(new AdministradorDTO
        {
            NomeCompleto = user.NomeCompleto,
            Email = user.Email
        });
        harness.Mapper.Setup(mapper => mapper.Map<AcademicoDTO>(user)).Returns(new AcademicoDTO
        {
            NomeCompleto = user.NomeCompleto,
            Email = user.Email,
            Instituicao = "IFPE"
        });

        var result = await harness.Controller.ObterPeloId(1);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.IsType(expectedDto, ok.Value);
    }

    [Fact]
    public async Task ObterPeloIdDoMentoradoVinculadoUsaProjecaoDeAcompanhamento()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("5", NivelUsuario.Mentor));
        var mentee = User(6, NivelUsuario.Mentorado, TipoUsuario.Academico, responsibleId: 5);
        harness.SetupSingleUser(mentee);
        var projection = new UsuarioAcompanhamentoDTO { NomeCompleto = mentee.NomeCompleto, Email = mentee.Email };
        harness.Mapper.Setup(mapper => mapper.Map<UsuarioAcompanhamentoDTO>(mentee)).Returns(projection);

        var result = await harness.Controller.ObterPeloId(6);

        Assert.Same(projection, Assert.IsType<OkObjectResult>(result).Value);
    }

    [Fact]
    public async Task DependentesDeResponsavelInvisivelRetornamNotFound()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("5", NivelUsuario.Mentor));
        harness.SetupSingleUser(null);

        AssertResourceNotFound(await harness.Controller.ObterDependentes(8));
        AssertResourceNotFound(await harness.Controller.ObterEmprestimosDosDependentes(8));
    }

    [Fact]
    public async Task EmprestimosDeResponsavelSemDependentesRetornamListaVaziaSemConsultarEmprestimos()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("5", NivelUsuario.Mentor));
        harness.SetupSingleUser(User(5, NivelUsuario.Mentor, TipoUsuario.Academico));
        harness.SetupUserList([]);

        var result = await harness.Controller.ObterEmprestimosDosDependentes(5);

        Assert.Empty(Assert.IsType<IEnumerable<object>>(Assert.IsType<OkObjectResult>(result).Value, exactMatch: false));
        harness.UnitOfWork.VerifyGet(work => work.EmprestimoRepository, Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-number")]
    public async Task AprovacaoDeDependentesSemIdentidadeNumericaEhProibida(string? subject)
    {
        var harness = Harness.Create(ControllerTestSupport.Principal(subject, NivelUsuario.Mentor));

        var result = await harness.Controller.ObterDependentesParaAprovacao(5);

        Assert.IsType<ForbidResult>(result);
        harness.Users.VerifyNoOtherCalls();
    }

    public static TheoryData<string> AtoresInaptosParaAprovarDependentes => new()
    {
        "inexistente",
        "desabilitado",
        "mentorado"
    };

    [Theory]
    [MemberData(nameof(AtoresInaptosParaAprovarDependentes))]
    public async Task AprovacaoDeDependentesExigeMentorOuAdministradorHabilitado(string cenario)
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("5", NivelUsuario.Mentor));
        harness.SetupSingleUser(cenario switch
        {
            "inexistente" => null,
            "desabilitado" => User(5, NivelUsuario.Mentor, TipoUsuario.Academico, StatusUsuario.Desabilitado),
            _ => User(5, NivelUsuario.Mentorado, TipoUsuario.Academico)
        });

        var result = await harness.Controller.ObterDependentesParaAprovacao(5);

        Assert.IsType<ForbidResult>(result);
        harness.UsuarioService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AprovacaoDeDependentesDeResponsavelInvisivelRetornaNotFound()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("1", NivelUsuario.Administrador));
        harness.SetupUserSequence(User(1, NivelUsuario.Administrador, TipoUsuario.Administrador), null);

        AssertResourceNotFound(await harness.Controller.ObterDependentesParaAprovacao(5));
    }

    [Fact]
    public async Task MentorNaoConsultaAprovacoesDeOutroResponsavel()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("5", NivelUsuario.Mentor));
        harness.SetupUserSequence(
            User(5, NivelUsuario.Mentor, TipoUsuario.Academico),
            User(7, NivelUsuario.Mentor, TipoUsuario.Academico));

        var result = await harness.Controller.ObterDependentesParaAprovacao(7);

        Assert.IsType<ForbidResult>(result);
        harness.UsuarioService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AdministradorConsultaAprovacoesDeQualquerResponsavel()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("1", NivelUsuario.Administrador));
        var actor = User(1, NivelUsuario.Administrador, TipoUsuario.Administrador);
        harness.SetupUserSequence(actor, User(7, NivelUsuario.Mentor, TipoUsuario.Academico));
        harness.SetupUserList([]);
        harness.UsuarioService.Setup(service => service.FiltrarSolicitacoesElegiveis(actor, It.IsAny<IEnumerable<Usuario>>()))
            .Returns([]);
        var projection = Array.Empty<UsuarioAprovacaoDTO>();
        harness.Mapper.Setup(mapper => mapper.Map<IEnumerable<UsuarioAprovacaoDTO>>(It.IsAny<object>())).Returns(projection);

        var result = await harness.Controller.ObterDependentesParaAprovacao(7);

        Assert.Same(projection, Assert.IsType<OkObjectResult>(result).Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("abc")]
    public async Task AprovacaoAdministrativaSemIdentidadeNumericaEhProibida(string? subject)
    {
        var harness = Harness.Create(ControllerTestSupport.Principal(subject, NivelUsuario.Administrador));

        Assert.IsType<ForbidResult>(await harness.Controller.ObterUsuariosParaAprovacao());
        harness.Users.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AprovacaoAdministrativaExigeAdministradorHabilitado(bool actorExists)
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("1", NivelUsuario.Administrador));
        harness.SetupSingleUser(actorExists
            ? User(1, NivelUsuario.Administrador, TipoUsuario.Administrador, StatusUsuario.Bloqueado)
            : null);

        Assert.IsType<ForbidResult>(await harness.Controller.ObterUsuariosParaAprovacao());
        harness.UsuarioService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CadastroDoTipoAdministradorEhProibido()
    {
        var harness = Harness.Create();
        var request = Registration();
        request.TipoUsuario = nameof(TipoUsuario.Administrador);

        var result = await harness.Controller.Adicionar(request);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(result).StatusCode);
        harness.UsuarioService.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("mentor-desabilitado@example.test")]
    public async Task CadastroDeMentoradoExigeResponsavelElegivel(string? responsibleEmail)
    {
        var harness = Harness.Create();
        harness.SetupSingleUser(User(5, NivelUsuario.Mentor, TipoUsuario.Academico, StatusUsuario.Desabilitado));
        var request = Registration(NivelUsuario.Mentorado);
        request.ResponsavelEmail = responsibleEmail;

        var result = await harness.Controller.Adicionar(request);

        var problem = ControllerTestSupport.AssertProblem(result, StatusCodes.Status400BadRequest);
        Assert.Equal("registration_responsible_invalid", problem.Extensions["code"]);
        harness.UsuarioService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CadastroComMensagemDeValidacaoSemCamposRetornaBadRequestGenerico()
    {
        var harness = Harness.Create();
        harness.UsuarioService.Setup(service => service.ValidarEstrutura(It.IsAny<AddUsuarioDTO>()))
            .Returns(UsuarioValidationResult.Invalid("Cadastro inconsistente."));

        var result = await harness.Controller.Adicionar(Registration());

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("Cadastro inconsistente.", ControllerTestSupport.ReadProperty<string>(badRequest.Value, "Message"));
        harness.Users.Verify(repository => repository.Criar(It.IsAny<Usuario>()), Times.Never);
    }

    [Fact]
    public async Task CadastroComEmailExistenteSemServicoDeReservaRetornaConflitoNeutro()
    {
        var harness = Harness.Create();
        harness.UsuarioService.Setup(service => service.ValidarEstrutura(It.IsAny<AddUsuarioDTO>()))
            .Returns(UsuarioValidationResult.Valid());
        harness.SetupSingleUser(User(30, NivelUsuario.Mentor, TipoUsuario.Academico));

        var result = await harness.Controller.Adicionar(Registration());

        var problem = ControllerTestSupport.AssertProblem(result, StatusCodes.Status409Conflict);
        Assert.Equal("registration_conflict", problem.Extensions["code"]);
        harness.Users.Verify(repository => repository.Criar(It.IsAny<Usuario>()), Times.Never);
    }

    [Fact]
    public async Task CadastroComSenhaRecusadaSemCodigoUsaCodigoGenerico()
    {
        var harness = Harness.Create();
        var request = Registration();
        var mapped = User(0, NivelUsuario.Mentor, TipoUsuario.Academico);
        harness.UsuarioService.Setup(service => service.ValidarEstrutura(request))
            .Returns(UsuarioValidationResult.Valid());
        harness.UsuarioService.Setup(service => service.PrepararSenhaCadastro(mapped, request.Senha))
            .Returns(new PasswordPolicyResult(false, null));
        harness.SetupSingleUser(null);
        harness.Mapper.Setup(mapper => mapper.Map<Academico>(request)).Returns(mapped);

        var result = await harness.Controller.Adicionar(request);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, objectResult.StatusCode);
        var problem = Assert.IsType<ValidationProblemDetails>(objectResult.Value);
        Assert.Equal("password_invalid", problem.Errors["senha"][0]);
        harness.Users.Verify(repository => repository.Criar(It.IsAny<Usuario>()), Times.Never);
    }

    [Fact]
    public async Task PatchSemDocumentoRetornaBadRequest()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("1", NivelUsuario.Administrador));

        var result = await harness.Controller.AtualizarParcialmente(1, null!);

        Assert.IsType<BadRequestResult>(result.Result);
    }

    [Fact]
    public async Task PatchSemServicoDePerfilConfiguradoFalhaFechado()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("1", NivelUsuario.Administrador));
        var patch = new JsonPatchDocument<UsuarioDTOPatchRequest>();
        patch.Replace(request => request.NomeCompleto, "Nome sintético");

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Controller.AtualizarParcialmente(1, patch));
    }

    [Fact]
    public async Task OperacoesDeContinuidadeSemGuardaConfiguradaFalhamFechado()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("1", NivelUsuario.Administrador));

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Controller.Delete(3));
        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Controller.ConcederPapelAdministrador(3));
        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Controller.AdminAprovarUsuario(3));
        harness.Users.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ConcessaoSemIdentidadeNumericaEhProibidaAntesDaTransacao()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal("admin", NivelUsuario.Administrador));

        Assert.IsType<ForbidResult>(await harness.Controller.ConcederPapelAdministrador(3));
        harness.Users.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null, 5)]
    [InlineData("5", 6)]
    public async Task DecisaoDeDependenteComIdentidadeAusenteOuDivergenteNaoEhAutorizada(string? subject, int expectedActorId)
    {
        var harness = Harness.Create(ControllerTestSupport.Principal(subject, NivelUsuario.Mentor));

        var result = await harness.Controller.AprovarUsuario(9, new AprovarDTO { AprovadorId = expectedActorId });

        Assert.Equal(
            "Você não tem permissão para processar este usuário dependente.",
            Assert.IsType<UnauthorizedObjectResult>(result).Value);
        harness.Users.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task IdentidadeDoTokenJwtPadraoEhAceitaQuandoNaoHaNameIdentifier()
    {
        var harness = Harness.Create(ControllerTestSupport.Principal(
            "5",
            NivelUsuario.Mentor,
            JwtRegisteredClaimNames.Sub));
        harness.SetupSingleUser(null);

        var result = await harness.Controller.ObterDependentesParaAprovacao(5);

        Assert.IsType<ForbidResult>(result);
        harness.Users.Verify(repository => repository.ObterAsync(
            It.IsAny<Expression<Func<Usuario, bool>>>(),
            It.IsAny<Func<IQueryable<Usuario>, IQueryable<Usuario>>?>()), Times.Once);
    }

    private static void AssertResourceNotFound(IActionResult result)
    {
        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(notFound.Value);
        Assert.Equal(StatusCodes.Status404NotFound, problem.Status);
        Assert.Equal("Recurso não encontrado.", problem.Title);
    }

    private static AddUsuarioDTO Registration(NivelUsuario level = NivelUsuario.Mentor) => new()
    {
        NomeCompleto = "Pessoa sintética",
        Email = "pessoa-sintetica@example.test",
        Senha = "synthetic registration password",
        NivelUsuario = level.ToString(),
        TipoUsuario = nameof(TipoUsuario.Academico),
        Instituicao = "IFPE",
        Cidade = "Recife",
        Curso = "ES"
    };

    internal static Academico User(
        int id,
        NivelUsuario level,
        TipoUsuario type,
        StatusUsuario status = StatusUsuario.Habilitado,
        int? responsibleId = null) => new()
    {
        Id = id,
        NomeCompleto = $"Usuário sintético {id}",
        Email = $"usuario-{id}@example.test",
        SenhaHash = "synthetic-hash",
        NivelUsuario = level,
        TipoUsuario = type,
        Status = status,
        ResponsavelId = responsibleId,
        Instituicao = "IFPE"
    };

    private sealed class Harness
    {
        private Harness(ClaimsPrincipal? user)
        {
            UnitOfWork.SetupGet(work => work.UsuarioRepository).Returns(Users.Object);
            Controller = new UsuariosController(
                NullLogger<UsuariosController>.Instance,
                Mock.Of<IUtilitiesService>(),
                UnitOfWork.Object,
                Mapper.Object,
                UsuarioService.Object,
                Mock.Of<INotificacaoService>())
            {
                ControllerContext = ControllerTestSupport.ContextWithProblemDetails(user)
            };
        }

        public UsuariosController Controller { get; }

        public Mock<IUnitOfWork> UnitOfWork { get; } = new();

        public Mock<IRepository<Usuario>> Users { get; } = new();

        public Mock<IMapper> Mapper { get; } = new();

        public Mock<IUsuarioService> UsuarioService { get; } = new(MockBehavior.Strict);

        public static Harness Create(ClaimsPrincipal? user = null) => new(user);

        public void SetupSingleUser(Usuario? user) =>
            Users.Setup(repository => repository.ObterAsync(
                    It.IsAny<Expression<Func<Usuario, bool>>>(),
                    It.IsAny<Func<IQueryable<Usuario>, IQueryable<Usuario>>?>()))
                .ReturnsAsync(user);

        public void SetupUserSequence(params Usuario?[] users)
        {
            var sequence = Users.SetupSequence(repository => repository.ObterAsync(
                It.IsAny<Expression<Func<Usuario, bool>>>(),
                It.IsAny<Func<IQueryable<Usuario>, IQueryable<Usuario>>?>()));
            foreach (var user in users)
                sequence = sequence.ReturnsAsync(user);
        }

        public void SetupUserList(IEnumerable<Usuario> users) =>
            Users.Setup(repository => repository.ObterTodosAsync(
                    It.IsAny<Expression<Func<Usuario, bool>>>(),
                    It.IsAny<Func<IQueryable<Usuario>, IQueryable<Usuario>>?>()))
                .ReturnsAsync(users);
    }
}
