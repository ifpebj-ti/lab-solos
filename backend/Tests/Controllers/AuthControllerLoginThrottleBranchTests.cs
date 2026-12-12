using System.Linq.Expressions;
using System.Net;
using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.DTOs.Auth;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Tests.Infrastructure;
using Tests.Security;

namespace Tests.Controllers;

/// <summary>
/// Ramos da admissão do login que dependem do limitador PostgreSQL real: bloqueio por tentativas,
/// capacidade esgotada, dependência indisponível e interrupções com uma tentativa já admitida.
/// </summary>
[Collection(ControllerPostgreSqlGroup.Name)]
public sealed class AuthControllerLoginThrottleBranchTests(PostgreSqlContainerFixture database) : IAsyncLifetime
{
    private static int _nextAddress;

    public async Task InitializeAsync()
    {
        await ControllerDatabase.EnsureMigratedAsync(database);
        await SecurityDatabase.ResetThrottleStateAsync(database);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task IdentificadorInvalidoConsomeQuotaDoIpEAteBloquearORetornoEhRateLimited()
    {
        await using var context = ControllerDatabase.CreateContext(database);
        var options = new AuthenticationProtectionOptions { Login = new LoginThrottleOptions { IpFailures = 1 } };
        var users = new Mock<IRepository<Usuario>>(MockBehavior.Strict);
        var address = NextAddress();

        var first = await Login(context, options, users, address).Login(Credentials(" \t "), CancellationToken.None);
        var second = await Login(context, options, users, address).Login(Credentials(" \t "), CancellationToken.None);

        Assert.Equal("Credenciais inválidas.", Assert.IsType<UnauthorizedObjectResult>(first).Value);
        var limited = ControllerTestSupport.AssertProblem(second, StatusCodes.Status429TooManyRequests);
        Assert.Equal("authentication_rate_limited", limited.Extensions["code"]);
        users.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CapacidadeDeBucketsEsgotadaRetornaRateLimitedSemConsultarConta()
    {
        await using var context = ControllerDatabase.CreateContext(database);
        var users = new Mock<IRepository<Usuario>>(MockBehavior.Strict);
        var controller = Login(
            context,
            new AuthenticationProtectionOptions(),
            users,
            NextAddress(),
            throttleOptions: new AuthenticationProtectionOptions { MaxBucketsPerScope = 0 });

        var result = await controller.Login(Credentials("pessoa@example.test"), CancellationToken.None);

        var limited = ControllerTestSupport.AssertProblem(result, StatusCodes.Status429TooManyRequests);
        Assert.Equal("authentication_rate_limited", limited.Extensions["code"]);
        Assert.False(string.IsNullOrEmpty(controller.Response.Headers.RetryAfter));
        users.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task LimitadorSemBancoAlcancavelRetornaIndisponivel()
    {
        await using var context = SecurityDatabase.CreateUnreachableContext();
        var users = new Mock<IRepository<Usuario>>(MockBehavior.Strict);
        var controller = Login(context, new AuthenticationProtectionOptions(), users, NextAddress());

        var result = await controller.Login(Credentials("pessoa@example.test"), CancellationToken.None);

        var unavailable = ControllerTestSupport.AssertProblem(result, StatusCodes.Status503ServiceUnavailable);
        Assert.Equal("authentication_protection_unavailable", unavailable.Extensions["code"]);
        users.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CancelamentoDoChamadorDepoisDaAdmissaoEncerraATentativaComoFalha()
    {
        await using var context = ControllerDatabase.CreateContext(database);
        using var cancellation = new CancellationTokenSource();
        var users = new Mock<IRepository<Usuario>>(MockBehavior.Strict);
        users.Setup(repository => repository.ObterAsync(
                It.IsAny<Expression<Func<Usuario, bool>>>(),
                It.IsAny<Func<IQueryable<Usuario>, IQueryable<Usuario>>?>()))
            .Returns(() =>
            {
                cancellation.Cancel();
                return Task.FromException<Usuario?>(new OperationCanceledException(cancellation.Token));
            });
        var options = new AuthenticationProtectionOptions
        {
            Login = new LoginThrottleOptions { IpFailures = 1, AccountFailures = 1 }
        };
        var address = NextAddress();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Login(context, options, users, address).Login(Credentials("cancelada@example.test"), cancellation.Token));

        // A tentativa interrompida conta como falha: a quota de uma falha já bloqueia o mesmo IP.
        var next = await Login(context, options, new Mock<IRepository<Usuario>>(MockBehavior.Strict), address)
            .Login(Credentials(" "), CancellationToken.None);
        ControllerTestSupport.AssertProblem(next, StatusCodes.Status429TooManyRequests);
    }

    [Fact]
    public async Task FalhaDeDependenciaDepoisDaAdmissaoDescartaATentativaERetornaIndisponivel()
    {
        await using var context = ControllerDatabase.CreateContext(database);
        var users = new Mock<IRepository<Usuario>>(MockBehavior.Strict);
        users.Setup(repository => repository.ObterAsync(
                It.IsAny<Expression<Func<Usuario, bool>>>(),
                It.IsAny<Func<IQueryable<Usuario>, IQueryable<Usuario>>?>()))
            .ThrowsAsync(new TimeoutException("synthetic account lookup timeout"));
        var options = new AuthenticationProtectionOptions { Login = new LoginThrottleOptions { IpFailures = 1 } };
        var address = NextAddress();

        var result = await Login(context, options, users, address)
            .Login(Credentials("pessoa@example.test"), CancellationToken.None);

        var unavailable = ControllerTestSupport.AssertProblem(result, StatusCodes.Status503ServiceUnavailable);
        Assert.Equal("authentication_protection_unavailable", unavailable.Extensions["code"]);
        // A tentativa descartada não consome a quota de uma falha do IP.
        var next = await Login(context, options, new Mock<IRepository<Usuario>>(MockBehavior.Strict), address)
            .Login(Credentials(" "), CancellationToken.None);
        Assert.IsType<UnauthorizedObjectResult>(next);
    }

    private static LoginDTO Credentials(string email) => new() { Email = email, Password = "synthetic password" };

    private static IPAddress NextAddress() =>
        IPAddress.Parse($"198.51.100.{Interlocked.Increment(ref _nextAddress) % 250 + 1}");

    private static AuthController Login(
        AppDbContext context,
        AuthenticationProtectionOptions options,
        Mock<IRepository<Usuario>> users,
        IPAddress address,
        AuthenticationProtectionOptions? throttleOptions = null)
    {
        var throttle = SecurityScenario.Throttle(context, TimeProvider.System, throttleOptions);
        var services = new ServiceCollection().AddSingleton(throttle).BuildServiceProvider();
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        unitOfWork.SetupGet(work => work.UsuarioRepository).Returns(users.Object);
        var httpContext = new DefaultHttpContext { RequestServices = services };
        httpContext.Connection.RemoteIpAddress = address;
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("lab.test");

        return new AuthController(
            ControllerTestSupport.JwtService(),
            unitOfWork.Object,
            Mock.Of<IPasswordChangeRateLimitService>(),
            new PasswordHasher<Usuario>(),
            Options.Create(options),
            Mock.Of<ISecretFileReader>(),
            ControllerTestSupport.Environment(),
            new AuthenticationProtectionTelemetry(NullLogger<AuthenticationProtectionTelemetry>.Instance),
            Mock.Of<ISessaoService>())
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }
}
