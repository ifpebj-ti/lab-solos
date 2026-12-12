using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace Tests.Controllers;

public sealed class AuthControllerBranchTests
{
    public static TheoryData<string> FalhasDeProtecaoAninhadas => new()
    {
        "io",
        "argumento",
        "opcoes"
    };

    [Theory]
    [MemberData(nameof(FalhasDeProtecaoAninhadas))]
    public async Task LogoutReconheceFalhaDeProtecaoNaCadeiaDeExcecoesInternas(string kind)
    {
        Exception inner = kind switch
        {
            "io" => new IOException("synthetic session store I/O failure"),
            "argumento" => new ArgumentException("synthetic session store argument failure"),
            _ => new OptionsValidationException("Session", typeof(object), ["synthetic invalid option"])
        };
        var sessions = new Mock<ISessaoService>(MockBehavior.Strict);
        sessions.Setup(service => service.RevogarAsync(
                It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AggregateException("synthetic wrapper", inner));
        var controller = Controller(sessions.Object);

        var result = await controller.Logout(CancellationToken.None);

        var problem = ControllerTestSupport.AssertProblem(result, StatusCodes.Status503ServiceUnavailable);
        Assert.Equal("authentication_protection_unavailable", problem.Extensions["code"]);
        Assert.Equal("no-store", controller.Response.Headers.CacheControl);
    }

    [Fact]
    public async Task LogoutPropagaFalhaQueNaoEhDeProtecao()
    {
        var expected = new NotSupportedException("synthetic programming failure");
        var sessions = new Mock<ISessaoService>(MockBehavior.Strict);
        sessions.Setup(service => service.RevogarAsync(
                It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(expected);
        var controller = Controller(sessions.Object);

        var actual = await Assert.ThrowsAsync<NotSupportedException>(() => controller.Logout(CancellationToken.None));

        Assert.Same(expected, actual);
    }

    [Theory]
    [InlineData("sessao-opaca", null, false)]
    [InlineData("sessao-opaca", " ", false)]
    [InlineData(" ", "qualquer-prova", false)]
    [InlineData("sessao-opaca", "prova-curta", false)]
    public void ProvaCsrfRejeitaValoresAusentesOuDeTamanhoDiferente(
        string sessionId,
        string? proof,
        bool expected)
    {
        Assert.Equal(expected, SessaoCsrfProof.Matches(sessionId, proof));
    }

    [Fact]
    public void ProvaCsrfAceitaSomenteAProvaDaPropriaSessao()
    {
        var proof = SessaoCsrfProof.Create("sessao-opaca");
        var otherSessionProof = SessaoCsrfProof.Create("outra-sessao");

        Assert.True(SessaoCsrfProof.Matches("sessao-opaca", proof));
        Assert.False(SessaoCsrfProof.Matches("sessao-opaca", otherSessionProof));
    }

    private static AuthController Controller(ISessaoService sessions)
    {
        var context = ControllerTestSupport.HttpContextFor();
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("lab.test");

        return new AuthController(
            ControllerTestSupport.JwtService(),
            Mock.Of<IUnitOfWork>(),
            Mock.Of<IPasswordChangeRateLimitService>(),
            new PasswordHasher<Usuario>(),
            Options.Create(new AuthenticationProtectionOptions()),
            Mock.Of<ISecretFileReader>(),
            ControllerTestSupport.Environment(),
            new AuthenticationProtectionTelemetry(NullLogger<AuthenticationProtectionTelemetry>.Instance),
            sessions)
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };
    }
}
