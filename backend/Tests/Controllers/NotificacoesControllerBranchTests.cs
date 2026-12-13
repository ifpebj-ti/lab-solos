using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Tests.Controllers;

public sealed class NotificacoesControllerBranchTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("pessoa")]
    public async Task OperacoesDoDestinatarioSemIdentidadeNumericaNaoSaoAutorizadas(string? subject)
    {
        var service = new Mock<INotificacaoService>(MockBehavior.Strict);
        var controller = new NotificacoesController(service.Object, NullLogger<NotificacoesController>.Instance)
        {
            ControllerContext = ControllerTestSupport.ContextWithProblemDetails(
                ControllerTestSupport.Principal(subject))
        };

        AssertUserNotFound(await controller.ContarNaoLidas());
        AssertUserNotFound(await controller.ExcluirNotificacao(4));
        AssertUserNotFound(await controller.MarcarComoLida(4));
        service.VerifyNoOtherCalls();
    }

    private static void AssertUserNotFound(IActionResult result) =>
        Assert.Equal("Usuário não encontrado", Assert.IsType<UnauthorizedObjectResult>(result).Value);
}
