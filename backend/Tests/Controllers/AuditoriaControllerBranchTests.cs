using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.DTOs.Auditoria;
using LabSolos_Server_DotNet8.DTOs.Paginacao;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Tests.Controllers;

public sealed class AuditoriaControllerBranchTests
{
    public static TheoryData<string?> IdentidadesAdministrativasInvalidas => new()
    {
        null,
        "administrador",
        "0",
        "-7"
    };

    [Theory]
    [MemberData(nameof(IdentidadesAdministrativasInvalidas))]
    public async Task ConsultasSemIdentidadeAdministrativaPositivaSaoProibidasSemAdmissao(string? subject)
    {
        var policy = Policy();
        var controller = Controller(subject, policy);

        Assert.IsType<ForbidResult>(await controller.ObterLogs(new FiltroAuditoriaDTO(), "1", "10"));
        Assert.IsType<ForbidResult>(await controller.GerarRelatorio(new FiltroAuditoriaDTO()));
        Assert.IsType<ForbidResult>(await controller.Exportar(new FiltroAuditoriaDTO()));
        policy.Verify(item => item.AdmitQueryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        policy.Verify(item => item.AdmitExportAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task StatusDeAdmissaoDesconhecidoFalhaFechadoComoIndisponivel()
    {
        var policy = Policy();
        policy.Setup(item => item.AdmitQueryAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OperationAdmissionResult((OperationAdmissionStatus)99));
        var controller = Controller("7", policy);

        var result = await controller.GerarRelatorio(new FiltroAuditoriaDTO());

        var problem = ControllerTestSupport.AssertProblem(result, StatusCodes.Status503ServiceUnavailable);
        Assert.NotNull(problem.Extensions["code"]);
        Assert.Equal("no-store", controller.Response.Headers.CacheControl);
        policy.Verify(item => item.GerarRelatorioAsync(It.IsAny<FiltroAuditoriaDTO>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("auditor")]
    [InlineData("0")]
    public async Task ReclassificacaoSemAutorPositivoEhProibidaSemTocarOServico(string? subject)
    {
        var service = new Mock<IAuditoriaService>(MockBehavior.Strict);
        var controller = Controller(subject, Policy(), service);

        var result = await controller.MarcarComoSuspeito(3, Reclassification());

        Assert.IsType<ForbidResult>(result);
        service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ReclassificacaoDeEventoInexistenteRetornaNotFound()
    {
        var service = new Mock<IAuditoriaService>(MockBehavior.Strict);
        service.Setup(item => item.ReclassificarClassificacaoAsync(3, 7, 1, false, "Revisão sintética"))
            .ReturnsAsync(default(AuditClassificationRevision?));
        var controller = Controller("7", Policy(), service);

        var result = await controller.MarcarComoNaoSuspeito(3, Reclassification());

        Assert.IsType<NotFoundResult>(result);
        service.VerifyAll();
    }

    private static ReclassificarAuditoriaDTO Reclassification() => new()
    {
        RevisaoEsperada = 1,
        Justificativa = "Revisão sintética"
    };

    private static Mock<IAuditQueryPolicy> Policy()
    {
        var policy = new Mock<IAuditQueryPolicy>();
        policy.Setup(item => item.TryCreatePagination(
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                out It.Ref<ParametrosPaginacao>.IsAny,
                out It.Ref<string>.IsAny))
            .Returns((string? page, string? pageSize, out ParametrosPaginacao pagination, out string invalid) =>
                ParametrosPaginacao.TentarCriar(page, pageSize, out pagination, out invalid));
        return policy;
    }

    private static AuditoriaController Controller(
        string? subject,
        Mock<IAuditQueryPolicy> policy,
        Mock<IAuditoriaService>? service = null) =>
        new((service ?? new Mock<IAuditoriaService>()).Object, policy.Object, NullLogger<AuditoriaController>.Instance)
        {
            ControllerContext = ControllerTestSupport.ContextWithProblemDetails(
                ControllerTestSupport.Principal(subject))
        };
}
