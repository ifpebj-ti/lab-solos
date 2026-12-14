using System.Collections.Concurrent;
using System.Diagnostics;
using LabSolos_Server_DotNet8.Middlewares;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Logging.Abstractions;

namespace Tests.Middlewares;

/// <summary>
/// O middleware usa uma <see cref="ActivitySource"/> estática. Os testes rodam sem paralelismo para
/// que o ouvinte daqui não receba atividades de outros testes nem as entregue a eles.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ObservabilityMiddlewareGroup
{
    public const string Name = "Observability middleware";
}

[Collection(ObservabilityMiddlewareGroup.Name)]
public sealed class ObservabilityMiddlewareTests : IDisposable
{
    private const string TraceItemKey = "LabOn.InternalTraceId";
    private readonly ConcurrentQueue<Activity> _stopped = new();
    private ActivityListener? _listener;

    [Theory]
    [InlineData("GET", "GET")]
    [InlineData("HEAD", "HEAD")]
    [InlineData("POST", "POST")]
    [InlineData("PUT", "PUT")]
    [InlineData("PATCH", "PATCH")]
    [InlineData("DELETE", "DELETE")]
    [InlineData("OPTIONS", "OPTIONS")]
    [InlineData("TRACE", "OTHER")]
    [InlineData("CONNECT", "OTHER")]
    [InlineData("PURGE", "OTHER")]
    [InlineData("LOCK", "OTHER")]
    [InlineData("GOT", "OTHER")]
    [InlineData("DELETX", "OTHER")]
    [InlineData("get", "OTHER")]
    public async Task MethodTagKeepsOnlyKnownVerbsAndCollapsesTheRestToOther(string method, string expected)
    {
        StartListening();
        var context = new DefaultHttpContext();
        context.Request.Method = method;

        await CreateMiddleware(_ => Task.CompletedTask).InvokeAsync(context);

        Assert.Equal(expected, RootTag("http.request.method"));
    }

    [Theory]
    [InlineData("api/produtos/{id:int}", "api/produtos/{id:int}")]
    [InlineData("", "unmatched")]
    [InlineData("api/usuários", "unmatched")]
    [InlineData("api/items/{id} extra", "unmatched")]
    [InlineData("api/busca/{termo?}", "api/busca/{termo?}")]
    [InlineData("api/arquivos/{**caminho}", "api/arquivos/{**caminho}")]
    [InlineData("api/itens;x", "unmatched")]
    public async Task RouteTagUsesOnlySafeTemplatesFromRouteEndpoints(string template, string expected)
    {
        StartListening();
        var context = new DefaultHttpContext();
        context.SetEndpoint(new RouteEndpoint(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse(template),
            0,
            EndpointMetadataCollection.Empty,
            "synthetic"));

        await CreateMiddleware(_ => Task.CompletedTask).InvokeAsync(context);

        Assert.Equal(expected, RootTag("http.route"));
    }

    [Fact]
    public async Task RouteTagRejectsTemplatesLongerThanTwoHundredCharacters()
    {
        StartListening();
        var context = new DefaultHttpContext();
        var template = string.Concat(Enumerable.Repeat("segment/", 26));
        Assert.True(template.Length > 200);
        context.SetEndpoint(new RouteEndpoint(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse(template),
            0,
            EndpointMetadataCollection.Empty,
            "long"));

        await CreateMiddleware(_ => Task.CompletedTask).InvokeAsync(context);

        Assert.Equal("unmatched", RootTag("http.route"));
    }

    [Fact]
    public async Task NonRouteEndpointAndMissingEndpointAreReportedAsUnmatched()
    {
        StartListening();
        var withPlainEndpoint = new DefaultHttpContext();
        withPlainEndpoint.SetEndpoint(new Endpoint(_ => Task.CompletedTask, EndpointMetadataCollection.Empty, "plain"));

        await CreateMiddleware(_ => Task.CompletedTask).InvokeAsync(withPlainEndpoint);
        Assert.Equal("unmatched", RootTag("http.route"));

        await CreateMiddleware(_ => Task.CompletedTask).InvokeAsync(new DefaultHttpContext());
        Assert.Equal("unmatched", RootTag("http.route"));
    }

    [Fact]
    public async Task PipelineFailureStillRecordsStatusAndRestoresTheAmbientActivity()
    {
        StartListening();
        using var ambient = new Activity("synthetic-ambient").Start();
        var context = new DefaultHttpContext();
        var expected = new InvalidOperationException("synthetic pipeline failure");

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateMiddleware(current =>
            {
                current.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                Assert.NotSame(ambient, Activity.Current);
                throw expected;
            }).InvokeAsync(context));

        Assert.Same(expected, actual);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, RootTagObject("http.response.status_code"));
        Assert.Same(ambient, Activity.Current);
        var root = LastRoot();
        Assert.NotEqual(ambient.TraceId, root.TraceId);
        Assert.Contains(_stopped, activity => activity.OperationName == "application.request");
    }

    [Fact]
    public async Task WithoutListenersTheMiddlewareCreatesItsOwnW3CTraceForCorrelation()
    {
        var previous = Activity.Current;
        var context = new DefaultHttpContext();
        string? traceSeenByPipeline = null;

        await CreateMiddleware(current =>
        {
            traceSeenByPipeline = Activity.Current?.TraceId.ToString();
            return Task.CompletedTask;
        }).InvokeAsync(context);

        var correlation = Assert.IsType<string>(context.Items[TraceItemKey]);
        Assert.Matches("^[0-9a-f]{32}$", correlation);
        Assert.Equal(correlation, traceSeenByPipeline);
        Assert.Same(previous, Activity.Current);
    }

    public void Dispose() => _listener?.Dispose();

    private void StartListening()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ObservabilityMiddleware.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = _stopped.Enqueue
        };
        ActivitySource.AddActivityListener(_listener);
    }

    private static ObservabilityMiddleware CreateMiddleware(RequestDelegate next) =>
        new(next, NullLogger<ObservabilityMiddleware>.Instance);

    private Activity LastRoot() => _stopped.Last(activity => activity.OperationName == "http.request");

    private string? RootTag(string name) => LastRoot().GetTagItem(name) as string;

    private object? RootTagObject(string name) => LastRoot().GetTagItem(name);
}
