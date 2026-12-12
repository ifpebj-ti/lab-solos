using System.Security.Claims;
using System.Text.Json;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using Tests.Infrastructure;

namespace Tests.Controllers;

/// <summary>
/// Helpers de requisição compartilhados pelos testes de ramos dos controllers: contexto HTTP com a
/// fábrica de ProblemDetails do MVC, identidades sintéticas e leitura do contrato de resposta.
/// </summary>
internal static class ControllerTestSupport
{
    public static readonly DateTimeOffset FixedNow = new(2026, 11, 17, 15, 0, 0, TimeSpan.Zero);

    private static readonly IServiceProvider MvcServices = new ServiceCollection()
        .AddLogging()
        .AddMvcCore()
        .AddDataAnnotations()
        .Services
        .BuildServiceProvider();

    public static ControllerContext ContextWithProblemDetails(ClaimsPrincipal? user = null) => new()
    {
        HttpContext = HttpContextFor(user)
    };

    public static DefaultHttpContext HttpContextFor(ClaimsPrincipal? user = null) => new()
    {
        User = user ?? Anonymous(),
        RequestServices = MvcServices
    };

    public static ClaimsPrincipal Anonymous() => new(new ClaimsIdentity());

    public static ClaimsPrincipal Principal(string? userId, NivelUsuario? role = null, string claimType = ClaimTypes.NameIdentifier)
    {
        var claims = new List<Claim>();
        if (userId is not null)
            claims.Add(new Claim(claimType, userId));
        if (role is not null)
            claims.Add(new Claim(ClaimTypes.Role, role.Value.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "synthetic"));
    }

    public static ProductCivilDay CivilDay() => new(
        new ControlledTimeProvider(FixedNow),
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Products:TimeZone"] = "America/Sao_Paulo"
            })
            .Build());

    public static JwtService JwtService() => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "synthetic-controller-test-key-with-thirty-two-bytes",
            ["Jwt:Issuer"] = "controller-tests",
            ["Jwt:Audience"] = "controller-tests",
            ["Jwt:ExpiresInMinutes"] = "5"
        })
        .Build());

    public static IHostEnvironment Environment(string name = "IntegrationTesting")
    {
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(host => host.EnvironmentName).Returns(name);
        return environment.Object;
    }

    public static ProblemDetails AssertProblem(IActionResult result, int status)
    {
        var objectResult = Assert.IsType<ObjectResult>(result, exactMatch: false);
        Assert.Equal(status, objectResult.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(objectResult.Value, exactMatch: false);
        Assert.Equal(status, problem.Status);
        return problem;
    }

    public static T ReadProperty<T>(object? value, string name)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(value));
        return document.RootElement.GetProperty(name).Deserialize<T>()!;
    }
}
