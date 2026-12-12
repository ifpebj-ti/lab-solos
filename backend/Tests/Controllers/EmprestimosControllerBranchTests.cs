using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using AutoMapper;
using Core.DTOs.Mappings;
using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.DTOs.Emprestimos;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Tests.Controllers;

public sealed class EmprestimosControllerBranchTests
{
    [Fact]
    public async Task LeiturasSemContextoDeBancoFalhamFechado()
    {
        var controller = Controller(ControllerTestSupport.Principal("1", NivelUsuario.Administrador), context: null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.ObterTodosEmprestimosAsync());
    }

    [Fact]
    public async Task AprovadosAceitamIdentidadeDoTokenJwtPadrao()
    {
        await using var context = InMemoryContext();
        context.Usuarios.Add(new Usuario
        {
            Id = 8,
            NomeCompleto = "Mentor sintético",
            Email = "mentor-8@example.test",
            SenhaHash = "synthetic-hash",
            NivelUsuario = NivelUsuario.Mentor,
            Status = StatusUsuario.Habilitado
        });
        await context.SaveChangesAsync();
        var controller = Controller(
            ControllerTestSupport.Principal("8", NivelUsuario.Mentor, JwtRegisteredClaimNames.Sub),
            context);

        var result = await controller.ObterEmprestimosAprovadosUsuario(8);

        var loans = Assert.IsType<IEnumerable<EmprestimoAcompanhamentoDTO>>(
            Assert.IsType<OkObjectResult>(result).Value, exactMatch: false);
        Assert.Empty(loans);
    }

    public static TheoryData<string> IdentidadesAmbiguas => new()
    {
        "identificadores-divergentes",
        "identificador-nao-numerico"
    };

    [Theory]
    [MemberData(nameof(IdentidadesAmbiguas))]
    public async Task AprovadosComIdentidadeAmbiguaOuInvalidaRetornamNotFound(string cenario)
    {
        var claims = cenario == "identificadores-divergentes"
            ? new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "8"),
                new Claim(JwtRegisteredClaimNames.Sub, "9"),
                new Claim(ClaimTypes.Role, nameof(NivelUsuario.Mentor))
            }
            : new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "+8"),
                new Claim(ClaimTypes.Role, nameof(NivelUsuario.Mentor))
            };
        var controller = Controller(new ClaimsPrincipal(new ClaimsIdentity(claims, "synthetic")), context: null);

        var result = await controller.ObterEmprestimosAprovadosUsuario(8);

        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<NotFoundObjectResult>(result).Value);
        Assert.Equal(StatusCodes.Status404NotFound, problem.Status);
    }

    [Fact]
    public async Task CriacaoSemPrincipalNaRequisicaoNaoEhAutorizada()
    {
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var controller = Controller(principal: null, context: null, unitOfWork: unitOfWork, nullPrincipal: true);

        var result = await controller.Adicionar(new AddEmprestimoDTO { Produtos = [] });

        Assert.Equal("Usuário não autenticado.", Assert.IsType<UnauthorizedObjectResult>(result).Value);
        unitOfWork.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DecisaoSemPrincipalOuSemIdentidadeNaoEhAutorizada()
    {
        var decisions = new Mock<ILoanDecisionService>(MockBehavior.Strict);
        var withoutPrincipal = Controller(principal: null, context: null, nullPrincipal: true);
        var withoutIdentity = Controller(new ClaimsPrincipal(), context: null);

        var first = await withoutPrincipal.AprovarEmprestimo(5, decisions.Object);
        var second = await withoutIdentity.ReprovarEmprestimo(5, decisions.Object);

        Assert.Equal("Usuário não autenticado.", Assert.IsType<UnauthorizedObjectResult>(first).Value);
        Assert.Equal("Usuário não autenticado.", Assert.IsType<UnauthorizedObjectResult>(second).Value);
        decisions.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DevolucaoSemServicosObrigatoriosFalhaFechado()
    {
        await using var context = InMemoryContext();
        var controller = Controller(ControllerTestSupport.Principal("4", NivelUsuario.Mentorado), context);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            controller.DevolverEmprestimo(12, auditService: null, productCivilDay: ControllerTestSupport.CivilDay()));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            controller.DevolverEmprestimo(12, Mock.Of<IAuditoriaService>(), productCivilDay: null));
    }

    private static AppDbContext InMemoryContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"EmprestimosControllerBranchTests-{Guid.NewGuid():N}")
            .Options);

    private static EmprestimosController Controller(
        ClaimsPrincipal? principal,
        AppDbContext? context,
        Mock<IUnitOfWork>? unitOfWork = null,
        bool nullPrincipal = false)
    {
        HttpContext httpContext;
        if (nullPrincipal)
        {
            var request = new Mock<HttpContext>();
            request.SetupGet(item => item.User).Returns(default(ClaimsPrincipal)!);
            request.SetupGet(item => item.RequestServices)
                .Returns(ControllerTestSupport.HttpContextFor().RequestServices);
            httpContext = request.Object;
        }
        else
        {
            httpContext = ControllerTestSupport.HttpContextFor(principal);
        }

        var mapper = new MapperConfiguration(
            configuration => configuration.AddProfile<EmprestimoMappingProfile>(),
            NullLoggerFactory.Instance).CreateMapper();
        return new EmprestimosController(
            (unitOfWork ?? new Mock<IUnitOfWork>()).Object,
            mapper,
            Mock.Of<INotificacaoService>(),
            TimeProvider.System,
            context)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }
}

/// <summary>
/// Admissão de criação de empréstimo com o limitador sem banco alcançável. Fica na coleção sem
/// paralelismo porque a política de admissão registra telemetria compartilhada.
/// </summary>
[Collection(ControllerPostgreSqlGroup.Name)]
public sealed class EmprestimosControllerAdmissionBranchTests
{
    [Fact]
    public async Task CriacaoComAdmissaoIndisponivelFalhaFechadoAntesDaTransacao()
    {
        await using var unreachable = Tests.Security.SecurityDatabase.CreateUnreachableContext();
        var admission = new LabSolos_Server_DotNet8.Services.Security.OperationAdmissionPolicy(
            Tests.Security.SecurityScenario.Throttle(unreachable, TimeProvider.System),
            Tests.Security.SecurityScenario.KeyFactory(),
            NullLogger<LabSolos_Server_DotNet8.Services.Security.OperationAdmissionPolicy>.Instance);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var controller = new EmprestimosController(
            unitOfWork.Object,
            Mock.Of<IMapper>(),
            Mock.Of<INotificacaoService>(),
            TimeProvider.System,
            operationAdmissionPolicy: admission)
        {
            ControllerContext = ControllerTestSupport.ContextWithProblemDetails(
                ControllerTestSupport.Principal("21", NivelUsuario.Mentorado))
        };

        var result = await controller.Adicionar(new AddEmprestimoDTO
        {
            DiasParaDevolucao = LoanDomainRules.ReturnPeriodDays,
            Produtos = [new ProdutoQuantidadeDTO { ProdutoId = 44, Quantidade = 1 }]
        });

        var problem = ControllerTestSupport.AssertProblem(result, StatusCodes.Status503ServiceUnavailable);
        Assert.NotNull(problem.Extensions["code"]);
        Assert.Equal("no-store", controller.Response.Headers.CacheControl);
        unitOfWork.VerifyNoOtherCalls();
    }
}
