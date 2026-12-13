using System.Net;
using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.DTOs.Email;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Tests.Controllers;

/// <summary>
/// Ramos de encaminhamento da rota legada de redefinição. As asserções ficam no status e nos
/// argumentos repassados ao serviço; os textos do controller são cobertos pela tarefa de codificação.
/// </summary>
public sealed class EmailControllerBranchTests
{
    [Fact]
    public async Task RotaLegadaSemCorpoRepassaCamposAusentesAoServico()
    {
        var resets = ResetService(null, null, null, null);
        var controller = Controller(resets);

        var result = await controller.RedefinirSenha(null, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        resets.VerifyAll();
        Assert.Equal("no-store", controller.Response.Headers.CacheControl);
    }

    [Fact]
    public async Task RotaLegadaSemConfirmacaoUsaANovaSenhaComoConfirmacao()
    {
        var resets = ResetService("pessoa@example.test", "token-sintetico", "nova senha sintetica longa", "nova senha sintetica longa");
        var controller = Controller(resets);

        var result = await controller.RedefinirSenha(
            new RedefinirSenhaDTO
            {
                Email = "pessoa@example.test",
                Token = "token-sintetico",
                NovaSenha = "nova senha sintetica longa"
            },
            CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        resets.VerifyAll();
    }

    [Fact]
    public async Task RotaLegadaComConfirmacaoExplicitaARepassaSemSubstituir()
    {
        var resets = ResetService("pessoa@example.test", "token-sintetico", "nova senha sintetica longa", "outra confirmacao");
        var controller = Controller(resets);

        var result = await controller.RedefinirSenha(
            new RedefinirSenhaDTO
            {
                Email = "pessoa@example.test",
                Token = "token-sintetico",
                NovaSenha = "nova senha sintetica longa",
                Confirmacao = "outra confirmacao"
            },
            CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        resets.VerifyAll();
    }

    private static Mock<IPasswordResetService> ResetService(
        string? email,
        string? token,
        string? newPassword,
        string? confirmation)
    {
        var resets = new Mock<IPasswordResetService>(MockBehavior.Strict);
        resets.Setup(service => service.ResetPasswordAsync(
                email,
                token,
                newPassword,
                confirmation,
                true,
                It.IsAny<IPAddress?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(CredentialChangeResult.Success());
        return resets;
    }

    private static EmailController Controller(Mock<IPasswordResetService> resets) => new(
        Mock.Of<IEmailService>(),
        resets.Object,
        Mock.Of<IPasswordRecoveryRequestService>(),
        NullLogger<EmailController>.Instance)
    {
        ControllerContext = ControllerTestSupport.ContextWithProblemDetails()
    };
}
