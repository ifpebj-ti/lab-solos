using System.Data.Common;
using System.Net;
using System.Security.Claims;
using LabSolos_Server_DotNet8.DTOs.Auditoria;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Middlewares;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Tests.Middlewares;

/// <summary>Ramos de classificação, identidade, falha secundária e expurgo do middleware de auditoria.</summary>
public sealed class AuditoriaMiddlewareBranchTests
{
    [Theory]
    [InlineData(StatusCodes.Status200OK)]
    [InlineData(StatusCodes.Status204NoContent)]
    [InlineData(StatusCodes.Status400BadRequest)]
    [InlineData(StatusCodes.Status404NotFound)]
    [InlineData(StatusCodes.Status409Conflict)]
    public async Task SuccessfulAndOrdinaryClientErrorsAreNotAudited(int status)
    {
        var audit = new AuditRecorder();
        var context = new DefaultHttpContext();

        await audit.CreateMiddleware(StatusResponse(status)).InvokeAsync(context);

        Assert.Empty(audit.Events);
        Assert.Equal(status, context.Response.StatusCode);
    }

    [Fact]
    public async Task ServerErrorFromAuthenticatedUserIsAFailureAttributedToTheUser()
    {
        var audit = new AuditRecorder();
        var context = new DefaultHttpContext { User = Authenticated("42"), TraceIdentifier = "trace-0001" };
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");
        context.SetEndpoint(ControllerEndpoint("Produtos"));

        await audit.CreateMiddleware(StatusResponse(StatusCodes.Status503ServiceUnavailable)).InvokeAsync(context);

        var recorded = Assert.Single(audit.Events);
        Assert.Equal(CodigoEventoAuditoria.FalhaOperacao, recorded.Event.CodigoEvento);
        Assert.Equal(OrigemConfiavelAuditoria.UsuarioAutenticado, recorded.Event.OrigemConfiavel);
        Assert.Equal(ResultadoOperacaoAuditoria.Falha, recorded.Event.Resultado);
        Assert.Equal("Produtos", recorded.Event.ReferenciaRecurso);
        Assert.Equal("trace-0001", recorded.Event.CorrelationId);
        Assert.Null(recorded.Event.TipoAcaoDiagnostica);
        Assert.Equal(42, recorded.UserId);
        Assert.Equal("203.0.113.9", recorded.IpAddress);
    }

    [Fact]
    public async Task ServerErrorWithoutIdentityIsAFailureWithoutTrustedActor()
    {
        var audit = new AuditRecorder();
        var context = new DefaultHttpContext();

        await audit.CreateMiddleware(StatusResponse(StatusCodes.Status500InternalServerError)).InvokeAsync(context);

        var recorded = Assert.Single(audit.Events);
        Assert.Equal(CodigoEventoAuditoria.FalhaOperacao, recorded.Event.CodigoEvento);
        Assert.Equal(OrigemConfiavelAuditoria.SemAtorValido, recorded.Event.OrigemConfiavel);
        Assert.Null(recorded.UserId);
        Assert.Equal("127.0.0.1", recorded.IpAddress);
    }

    [Fact]
    public async Task UnauthenticatedLoginFailureIsAnAttemptWithoutValidIdentity()
    {
        var audit = new AuditRecorder();
        var context = new DefaultHttpContext();
        context.Request.Path = "/API/Auth/Login";

        await audit.CreateMiddleware(StatusResponse(StatusCodes.Status401Unauthorized)).InvokeAsync(context);

        var recorded = Assert.Single(audit.Events).Event;
        Assert.Equal(CodigoEventoAuditoria.TentativaSemIdentidadeValida, recorded.CodigoEvento);
        Assert.Equal(OrigemConfiavelAuditoria.SemAtorValido, recorded.OrigemConfiavel);
        Assert.Equal(ResultadoOperacaoAuditoria.Negado, recorded.Resultado);
        Assert.Equal(TipoAcaoAuditoria.LoginFalhado, recorded.TipoAcaoDiagnostica);
    }

    [Theory]
    [InlineData(StatusCodes.Status401Unauthorized, "/api/produtos")]
    [InlineData(StatusCodes.Status403Forbidden, "/api/auth/login")]
    public async Task DeniedRequestOutsideLoginIsAnUnauthorizedAccessAttempt(int status, string path)
    {
        var audit = new AuditRecorder();
        var context = new DefaultHttpContext();
        context.Request.Path = path;

        await audit.CreateMiddleware(StatusResponse(status)).InvokeAsync(context);

        var recorded = Assert.Single(audit.Events).Event;
        Assert.Equal(CodigoEventoAuditoria.TentativaSemIdentidadeValida, recorded.CodigoEvento);
        Assert.Equal(TipoAcaoAuditoria.TentativaAcessoNaoAutorizado, recorded.TipoAcaoDiagnostica);
    }

    [Fact]
    public async Task ForbiddenRequestFromAuthenticatedUserIsADeniedOperationOfThatUser()
    {
        var audit = new AuditRecorder();
        var context = new DefaultHttpContext { User = Authenticated("7") };

        await audit.CreateMiddleware(StatusResponse(StatusCodes.Status403Forbidden)).InvokeAsync(context);

        var recorded = Assert.Single(audit.Events);
        Assert.Equal(CodigoEventoAuditoria.FalhaOperacao, recorded.Event.CodigoEvento);
        Assert.Equal(OrigemConfiavelAuditoria.UsuarioAutenticado, recorded.Event.OrigemConfiavel);
        Assert.Equal(ResultadoOperacaoAuditoria.Negado, recorded.Event.Resultado);
        Assert.Equal(TipoAcaoAuditoria.TentativaAcessoNaoAutorizado, recorded.Event.TipoAcaoDiagnostica);
        Assert.Equal(7, recorded.UserId);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("+5")]
    [InlineData("not-a-number")]
    [InlineData("99999999999")]
    [InlineData(null)]
    public async Task AuthenticatedPrincipalWithoutValidPositiveIdentifierIsTreatedAsAnonymous(string? identifier)
    {
        var audit = new AuditRecorder();
        var context = new DefaultHttpContext { User = Authenticated(identifier) };

        await audit.CreateMiddleware(StatusResponse(StatusCodes.Status403Forbidden)).InvokeAsync(context);

        var recorded = Assert.Single(audit.Events);
        Assert.Null(recorded.UserId);
        Assert.Equal(CodigoEventoAuditoria.TentativaSemIdentidadeValida, recorded.Event.CodigoEvento);
    }

    [Fact]
    public async Task ServerErrorWithUnauthenticatedPrincipalClaimIgnoresTheClaim()
    {
        var audit = new AuditRecorder();
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "15")]))
        };

        await audit.CreateMiddleware(StatusResponse(StatusCodes.Status500InternalServerError)).InvokeAsync(context);

        var recorded = Assert.Single(audit.Events);
        Assert.Null(recorded.UserId);
        Assert.Equal(OrigemConfiavelAuditoria.SemAtorValido, recorded.Event.OrigemConfiavel);
    }

    [Fact]
    public async Task UnsafeTraceIdentifierAndControllerNameAreReplacedOrOmitted()
    {
        var audit = new AuditRecorder();
        var context = new DefaultHttpContext { TraceIdentifier = "unsafe trace <script>" };
        context.SetEndpoint(ControllerEndpoint("Produtos Controller!"));

        await audit.CreateMiddleware(StatusResponse(StatusCodes.Status500InternalServerError)).InvokeAsync(context);

        var recorded = Assert.Single(audit.Events).Event;
        Assert.Matches("^[0-9a-f]{32}$", recorded.CorrelationId);
        Assert.Null(recorded.ReferenciaRecurso);
    }

    [Fact]
    public async Task EndpointWithoutControllerDescriptorHasNoResourceReference()
    {
        var audit = new AuditRecorder();
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, EndpointMetadataCollection.Empty, "minimal"));

        await audit.CreateMiddleware(StatusResponse(StatusCodes.Status500InternalServerError)).InvokeAsync(context);

        Assert.Null(Assert.Single(audit.Events).Event.ReferenciaRecurso);
    }

    public static TheoryData<string> SecondaryAuditFailures() => new()
    {
        nameof(SyntheticDbException),
        nameof(DbUpdateException),
        nameof(InvalidOperationException),
        nameof(TimeoutException),
        nameof(OperationCanceledException),
        nameof(ArgumentException),
        nameof(FormatException)
    };

    private static Exception CreateSecondaryAuditFailure(string failureType) => failureType switch
    {
        nameof(SyntheticDbException) => new SyntheticDbException(),
        nameof(DbUpdateException) => new DbUpdateException("synthetic"),
        nameof(InvalidOperationException) => new InvalidOperationException("synthetic"),
        nameof(TimeoutException) => new TimeoutException("synthetic"),
        nameof(OperationCanceledException) => new OperationCanceledException("synthetic"),
        nameof(ArgumentException) => new ArgumentException("synthetic"),
        nameof(FormatException) => new FormatException("synthetic"),
        _ => throw new ArgumentOutOfRangeException(nameof(failureType), failureType, null)
    };

    [Theory]
    [MemberData(nameof(SecondaryAuditFailures))]
    public async Task SecondaryAuditFailuresAreLoggedWithoutChangingThePipelineResult(string failureType)
    {
        var failure = CreateSecondaryAuditFailure(failureType);
        var audit = new AuditRecorder { RecordFailure = failure, PurgeFailure = failure };
        var context = new DefaultHttpContext();

        await audit.CreateMiddleware(StatusResponse(StatusCodes.Status500InternalServerError)).InvokeAsync(context);

        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal(1, audit.PurgeCalls);
    }

    [Fact]
    public async Task UnexpectedAuditRecordingFailureEscapesTheMiddleware()
    {
        var audit = new AuditRecorder { RecordFailure = new NotSupportedException("synthetic defect") };

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            audit.CreateMiddleware(StatusResponse(StatusCodes.Status500InternalServerError))
                .InvokeAsync(new DefaultHttpContext()));

        Assert.Equal(0, audit.PurgeCalls);
    }

    [Fact]
    public async Task UnexpectedRetentionFailureEscapesAndReleasesTheSweepForTheNextRequest()
    {
        var audit = new AuditRecorder { PurgeFailure = new NotSupportedException("synthetic defect") };
        var middleware = audit.CreateMiddleware(StatusResponse(StatusCodes.Status200OK));

        await Assert.ThrowsAsync<NotSupportedException>(() => middleware.InvokeAsync(new DefaultHttpContext()));
        audit.PurgeFailure = null;
        await middleware.InvokeAsync(new DefaultHttpContext());

        Assert.Equal(2, audit.PurgeCalls);
    }

    [Fact]
    public async Task RetentionSweepRunsAtMostOncePerDayForTheSameMiddleware()
    {
        var audit = new AuditRecorder();
        var middleware = audit.CreateMiddleware(StatusResponse(StatusCodes.Status200OK));

        await middleware.InvokeAsync(new DefaultHttpContext());
        await middleware.InvokeAsync(new DefaultHttpContext());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            audit.CreateMiddleware(_ => throw new InvalidOperationException("synthetic")).InvokeAsync(new DefaultHttpContext()));

        Assert.Equal(2, audit.PurgeCalls);
    }

    [Fact]
    public async Task ConcurrentRequestDoesNotStartASecondRetentionSweep()
    {
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var audit = new AuditRecorder { PurgeGate = release.Task, PurgeStarted = started };
        var middleware = audit.CreateMiddleware(StatusResponse(StatusCodes.Status200OK));

        var first = middleware.InvokeAsync(new DefaultHttpContext());
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await middleware.InvokeAsync(new DefaultHttpContext());
        release.SetResult(0);
        await first;

        Assert.Equal(1, audit.PurgeCalls);
    }

    private static RequestDelegate StatusResponse(int status) => context =>
    {
        context.Response.StatusCode = status;
        return Task.CompletedTask;
    };

    private static ClaimsPrincipal Authenticated(string? identifier)
    {
        var claims = identifier is null
            ? new[] { new Claim(ClaimTypes.Name, "synthetic") }
            : new[] { new Claim(ClaimTypes.NameIdentifier, identifier) };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Synthetic"));
    }

    private static Endpoint ControllerEndpoint(string controllerName) => new(
        _ => Task.CompletedTask,
        new EndpointMetadataCollection(new ControllerActionDescriptor { ControllerName = controllerName }),
        controllerName);

    private sealed record RecordedAudit(CreateLogAuditoriaDTO Event, int? UserId, string? IpAddress);

    private sealed class SyntheticDbException() : DbException("synthetic database failure");

    private sealed class AuditRecorder
    {
        private int _purgeCalls;

        public List<RecordedAudit> Events { get; } = [];

        public Exception? RecordFailure { get; init; }

        public Exception? PurgeFailure { get; set; }

        public Task<int>? PurgeGate { get; init; }

        public TaskCompletionSource? PurgeStarted { get; init; }

        public int PurgeCalls => Volatile.Read(ref _purgeCalls);

        public AuditoriaMiddleware CreateMiddleware(RequestDelegate next)
        {
            var service = new Mock<IAuditoriaService>();
            service
                .Setup(instance => instance.RegistrarLogAsync(
                    It.IsAny<CreateLogAuditoriaDTO>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>()))
                .Returns((CreateLogAuditoriaDTO log, int? userId, string? ip, string? _) =>
                {
                    if (RecordFailure is not null)
                    {
                        return Task.FromException(RecordFailure);
                    }

                    lock (Events)
                    {
                        Events.Add(new RecordedAudit(log, userId, ip));
                    }

                    return Task.CompletedTask;
                });
            service
                .Setup(instance => instance.ExpurgarEventosExpiradosAsync(It.IsAny<DateTimeOffset?>()))
                .Returns(() =>
                {
                    Interlocked.Increment(ref _purgeCalls);
                    PurgeStarted?.TrySetResult();
                    if (PurgeFailure is not null)
                    {
                        return Task.FromException<int>(PurgeFailure);
                    }

                    return PurgeGate ?? Task.FromResult(0);
                });
            var services = new ServiceCollection().AddSingleton(service.Object).BuildServiceProvider();
            return new AuditoriaMiddleware(next, services.GetRequiredService<IServiceScopeFactory>());
        }
    }
}
