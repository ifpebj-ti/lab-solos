using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tests.Infrastructure;
using Tests.Integration;

namespace Tests.Startup;

[Collection(StartupPostgreSqlGroup.Name)]
public sealed class RequestPipelineStartupTests(PostgreSqlContainerFixture database)
{
    private const string Email = "startup-pipeline@example.test";
    private const string Password = "Synthetic startup pipeline password! 2026";
    private const string AllowedOrigin = "https://localhost";
    private static readonly string[] GenericValidationMessages = ["Verifique o valor informado."];
    private static readonly string[] ExpectedErrorKeys = ["", "dataFim"];

    [Fact]
    public async Task InvalidModelStateHidesExceptionDetailsAndListsOnlyInvalidFields()
    {
        await using var factory = new IntegrationWebApplicationFactory(database);
        await factory.RecreateDatabaseAsync();
        var behavior = factory.Services.GetRequiredService<IOptions<ApiBehaviorOptions>>().Value;
        var metadata = new EmptyModelMetadataProvider().GetMetadataForType(typeof(int));
        var modelState = new ModelStateDictionary { MaxAllowedErrors = 3 };
        modelState.SetModelValue("NomeProduto", "Ácido", "Ácido");
        modelState.MarkFieldValid("NomeProduto");
        modelState.AddModelError("DataFim", "O fim do intervalo deve ser posterior ao início.");
        modelState.AddModelError("Quantidade", new InvalidOperationException("synthetic internal detail"), metadata);
        // O terceiro erro estoura o limite: o MVC registra TooManyModelErrorsException na chave vazia.
        modelState.AddModelError("QuantidadeMinima", "Valor inválido.");
        var context = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor(), modelState);

        var result = Assert.IsType<BadRequestObjectResult>(behavior.InvalidModelStateResponseFactory(context));

        var problem = Assert.IsType<ValidationProblemDetails>(result.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
        Assert.Equal("Verifique os dados informados.", problem.Title);
        Assert.Equal("validation_failed", problem.Extensions["code"]);
        Assert.Equal(ExpectedErrorKeys, problem.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.All(problem.Errors.Values, messages => Assert.Equal(GenericValidationMessages, messages));
        var serialized = JsonSerializer.Serialize(problem);
        Assert.DoesNotContain("synthetic internal detail", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("posterior", serialized, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CookieSessionsNeedTheCsrfProofForNonPostWrites()
    {
        await using var factory = new IntegrationWebApplicationFactory(database);
        await factory.RecreateDatabaseAsync();
        await SeedUserAsync(factory);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(AllowedOrigin),
            HandleCookies = false
        });
        var cookie = await LoginAsync(client);
        var csrfToken = await ReadCsrfTokenAsync(client, cookie);

        using (var withoutProof = await MarkNotificationsAsReadAsync(client, cookie, csrfToken: null))
        {
            Assert.Equal(HttpStatusCode.Forbidden, withoutProof.StatusCode);
            Assert.Contains("no-store", withoutProof.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
        }

        using var withProof = await MarkNotificationsAsReadAsync(client, cookie, csrfToken);
        // A prova CSRF libera a requisição; o controller recusa a lista vazia.
        Assert.Equal(HttpStatusCode.BadRequest, withProof.StatusCode);
    }

    private static async Task SeedUserAsync(IntegrationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = JwtSessionVersionTests.CreateUser();
        user.Email = Email;
        user.SenhaHash = new PasswordHasher<Usuario>().HashPassword(user, Password);
        context.Usuarios.Add(user);
        await context.SaveChangesAsync();
    }

    private static async Task<string> LoginAsync(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/login")
        {
            Content = JsonContent.Create(new { email = Email, password = Password })
        };
        request.Headers.Add("Origin", AllowedOrigin);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Assert.Single(response.Headers.GetValues("Set-Cookie")).Split(';', 2)[0];
    }

    private static async Task<string> ReadCsrfTokenAsync(HttpClient client, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/Auth/session");
        request.Headers.Add("Cookie", cookie);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return payload.RootElement.GetProperty("csrfToken").GetString()!;
    }

    private static Task<HttpResponseMessage> MarkNotificationsAsReadAsync(
        HttpClient client,
        string cookie,
        string? csrfToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, "/api/Notificacoes/marcar-lidas")
        {
            Content = JsonContent.Create(new { notificacaoIds = Array.Empty<int>() })
        };
        request.Headers.Add("Cookie", cookie);
        request.Headers.Add("Origin", AllowedOrigin);
        if (csrfToken is not null)
            request.Headers.Add("X-CSRF-Token", csrfToken);
        return SendAndDisposeAsync(client, request);
    }

    private static async Task<HttpResponseMessage> SendAndDisposeAsync(HttpClient client, HttpRequestMessage request)
    {
        using (request)
        {
            return await client.SendAsync(request);
        }
    }
}
