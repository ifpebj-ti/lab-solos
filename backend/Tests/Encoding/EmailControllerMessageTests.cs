using System.Text.Json;
using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.DTOs.Email;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Tests.EncodingRegression;

public sealed class EmailControllerMessageTests
{
    [Fact]
    public async Task PasswordResetRequestAnswersWithReadableNeutralMessage()
    {
        var controller = CreateController();

        var result = Assert.IsType<AcceptedResult>(
            await controller.RequestPasswordReset(null, CancellationToken.None));

        var message = JsonDocument.Parse(JsonSerializer.Serialize(result.Value))
            .RootElement.GetProperty("message").GetString();
        Assert.Equal("Se a conta estiver apta, enviaremos as instruções.", message);
    }

    [Fact]
    public void TestEmailIsSentWithReadableBody()
    {
        var email = new Mock<IEmailService>();
        var controller = CreateController(email.Object);

        controller.EnviarEmail("destino@example.org");

        email.Verify(service => service.EnviarEmail(
            "destino@example.org",
            "Teste de E-mail",
            "Este é um e-mail de teste enviado pelo sistema."), Times.Once);
    }

    [Theory]
    [InlineData(CredentialErrorCodes.ConfirmationMismatch, "confirmation", "A confirmação da nova senha não confere.")]
    [InlineData(CredentialErrorCodes.PasswordResetInvalid, "code", "O código de redefinição é inválido ou expirou.")]
    [InlineData("password_required", "newPassword", "A nova senha é obrigatória.")]
    [InlineData("password_too_short", "newPassword", "A nova senha deve ter pelo menos 15 caracteres.")]
    [InlineData("password_too_long", "newPassword", "A nova senha deve ter no máximo 128 caracteres.")]
    [InlineData("password_common", "newPassword", "A nova senha é muito comum.")]
    [InlineData("password_invalid", "newPassword", "A nova senha é inválida.")]
    public async Task ResetValidationFailureExplainsTheProblemInReadablePortuguese(
        string code,
        string field,
        string expectedMessage)
    {
        var controller = CreateController(
            passwordResetService: ResetReturning(CredentialChangeResult.ValidationFailed(code)));

        var result = await controller.ResetPassword(new PasswordResetDTO(), CancellationToken.None);

        var details = Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(result).Value);
        Assert.Equal("Não foi possível redefinir a senha.", details.Title);
        Assert.Equal(new[] { code, expectedMessage }, details.Errors[field]);
    }

    [Fact]
    public async Task ResetConflictExplainsTheProblemInReadablePortuguese()
    {
        var controller = CreateController(
            passwordResetService: ResetReturning(CredentialChangeResult.Conflict()));

        var result = await controller.ResetPassword(new PasswordResetDTO(), CancellationToken.None);

        var details = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(result).Value);
        Assert.Equal("A credencial foi alterada por outra solicitação.", details.Title);
    }

    private static IPasswordResetService ResetReturning(CredentialChangeResult result)
    {
        var reset = new Mock<IPasswordResetService>();
        reset.Setup(service => service.ResetPasswordAsync(
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<bool>(),
                It.IsAny<System.Net.IPAddress?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(result);
        return reset.Object;
    }

    private static EmailController CreateController(
        IEmailService? emailService = null,
        IPasswordResetService? passwordResetService = null)
    {
        var controller = new EmailController(
            emailService ?? Mock.Of<IEmailService>(),
            passwordResetService ?? Mock.Of<IPasswordResetService>(),
            Mock.Of<IPasswordRecoveryRequestService>(),
            NullLogger<EmailController>.Instance);
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        return controller;
    }
}
