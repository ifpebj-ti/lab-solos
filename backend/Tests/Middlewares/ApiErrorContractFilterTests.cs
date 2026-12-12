using LabSolos_Server_DotNet8.Middlewares;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace Tests.Middlewares;

/// <summary>
/// Contrato público de erro aplicado aos resultados das rotas /api: origem do status, preservação de
/// ProblemDetails conhecidos e cópia apenas de campos públicos nomeados.
/// </summary>
public sealed class ApiErrorContractFilterTests
{
    private static readonly string[] ArrayPayload = ["code"];

    private const string TraceId = "trace-filter-0001";

    [Fact]
    public async Task ResultsOutsideTheApiAreNotRewritten()
    {
        var original = new ObjectResult(new { code = "internal" }) { StatusCode = 400 };
        var (context, nextCalls) = await ExecuteAsync("/health", original);

        Assert.Same(original, context.Result);
        Assert.Equal(1, nextCalls);
    }

    [Fact]
    public async Task SuccessfulApiResultsAreNotRewritten()
    {
        var original = new EmptyResult();
        var (context, _) = await ExecuteAsync("/api/produtos", original);

        Assert.Same(original, context.Result);
        Assert.False(context.HttpContext.Items.ContainsKey("ApiErrorCode"));
    }

    [Fact]
    public async Task KnownProblemWithoutResultStatusUsesTheProblemStatusAndKeepsItsDetails()
    {
        var known = new ProblemDetails { Status = 404, Title = "Produto sintético ausente" };
        known.Extensions["code"] = "product_not_found";
        var (context, _) = await ExecuteAsync("/api/produtos/7", new ObjectResult(known));

        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(404, result.StatusCode);
        Assert.Same(known, result.Value);
        Assert.Equal("product_not_found", known.Extensions["code"]);
        Assert.Equal(TraceId, known.Extensions["correlationId"]);
        Assert.Contains("application/problem+json", result.ContentTypes);
        Assert.Equal("product_not_found", context.HttpContext.Items["ApiErrorCode"]);
    }

    [Fact]
    public async Task ProblemWithoutAnyStatusFallsBackToTheResponseStatus()
    {
        var known = new ProblemDetails { Title = "Sem status" };
        var (context, _) = await ExecuteAsync("/api/produtos", new ObjectResult(known), responseStatus: 409);

        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(409, result.StatusCode);
        Assert.Equal(409, known.Status);
        Assert.Equal("operation_conflict", known.Extensions["code"]);
    }

    [Fact]
    public async Task DomainPayloadCopiesOnlyNamedPublicFields()
    {
        var payload = new
        {
            code = "loan_insufficient_stock",
            errors = new Dictionary<string, string[]> { ["quantidade"] = ["Informe menos."] },
            retryAfter = 30,
            field = "quantidade",
            secret = "não deve vazar"
        };
        var (context, _) = await ExecuteAsync("/api/emprestimos", new ObjectResult(payload), responseStatus: 409);

        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(context.Result).Value);
        Assert.Equal(409, problem.Status);
        Assert.Equal("loan_insufficient_stock", problem.Extensions["code"]);
        var errors = Assert.IsType<Dictionary<string, string[]>>(problem.Extensions["errors"]);
        Assert.Equal(["Informe menos."], errors["quantidade"]);
        Assert.Equal(30m, problem.Extensions["retryAfter"]);
        Assert.Equal("quantidade", problem.Extensions["field"]);
        Assert.False(problem.Extensions.ContainsKey("secret"));
    }

    [Fact]
    public async Task PublicFieldsWithUnsupportedShapesAreIgnoredOrCopiedAsText()
    {
        var payload = new { code = true, errors = "Texto de erro", retryAfter = default(int?), field = new[] { "a" } };
        var (context, _) = await ExecuteAsync(
            "/api/emprestimos",
            new ObjectResult(payload) { StatusCode = 400 });

        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(context.Result).Value);
        Assert.Equal("validation_failed", problem.Extensions["code"]);
        Assert.Equal("Texto de erro", problem.Extensions["errors"]);
        Assert.False(problem.Extensions.ContainsKey("retryAfter"));
        Assert.False(problem.Extensions.ContainsKey("field"));
    }

    [Fact]
    public async Task NonObjectPayloadKeepsTheGenericProblem()
    {
        var (context, _) = await ExecuteAsync(
            "/api/emprestimos",
            new ObjectResult(ArrayPayload) { StatusCode = 403 });

        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(context.Result).Value);
        Assert.Equal("access_denied", problem.Extensions["code"]);
        Assert.Equal(TraceId, problem.Extensions["correlationId"]);
    }

    [Fact]
    public async Task ServerFailuresNeverExposeTheOriginalPayload()
    {
        var known = new ProblemDetails { Status = 503, Detail = "Detalhe interno" };
        var (context, _) = await ExecuteAsync("/api/produtos", new ObjectResult(known) { StatusCode = 503 });

        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(context.Result).Value);
        Assert.NotSame(known, problem);
        Assert.Null(problem.Detail);
        Assert.Equal("service_unavailable", problem.Extensions["code"]);
    }

    [Fact]
    public async Task StatusCodeResultsAreTranslatedToTheGenericContract()
    {
        var (context, _) = await ExecuteAsync("/api/produtos", new StatusCodeResult(500));

        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(500, result.StatusCode);
        Assert.Equal("operation_failed", context.HttpContext.Items["ApiErrorCode"]);
    }

    [Theory]
    [InlineData(400, "validation_failed")]
    [InlineData(401, "authentication_required")]
    [InlineData(403, "access_denied")]
    [InlineData(404, "resource_not_found")]
    [InlineData(409, "operation_conflict")]
    [InlineData(413, "request_body_too_large")]
    [InlineData(429, "admission_rate_limited")]
    [InlineData(503, "service_unavailable")]
    [InlineData(418, "operation_failed")]
    public void EachStatusHasAStablePublicCode(int status, string code)
    {
        var problem = ApiErrorContractFilter.CreateProblem(status, TraceId);

        Assert.Equal(status, problem.Status);
        Assert.Equal(code, problem.Extensions["code"]);
        Assert.Equal(TraceId, problem.Extensions["correlationId"]);
        Assert.False(string.IsNullOrWhiteSpace(problem.Title));
    }

    private static async Task<(ResultExecutingContext Context, int NextCalls)> ExecuteAsync(
        string path,
        IActionResult result,
        int responseStatus = 200)
    {
        var httpContext = new DefaultHttpContext { TraceIdentifier = TraceId };
        httpContext.Request.Path = path;
        httpContext.Response.StatusCode = responseStatus;
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var filters = new List<IFilterMetadata>();
        var controller = new object();
        var context = new ResultExecutingContext(actionContext, filters, result, controller);
        var nextCalls = 0;

        await new ApiErrorContractFilter().OnResultExecutionAsync(context, () =>
        {
            nextCalls++;
            return Task.FromResult(new ResultExecutedContext(actionContext, filters, context.Result, controller));
        });

        return (context, nextCalls);
    }
}
