using System.Buffers;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Routing;

namespace LabSolos_Server_DotNet8.Middlewares;

/// <summary>Emits only explicitly selected, low-cardinality request metadata.</summary>
public sealed class ObservabilityMiddleware(RequestDelegate next, ILogger<ObservabilityMiddleware> logger)
{
    public const string SourceName = "LabOn.Observability";
    internal const string TraceKey = "LabOn.InternalTraceId";
    private static readonly ActivitySource Source = new(SourceName);
    private static readonly Meter Meter = new(SourceName);
    private static readonly Counter<long> Requests = Meter.CreateCounter<long>("labon.http.requests");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("labon.http.duration", "s");
    private static readonly Action<ILogger, string, int, Exception?> RequestLog = LoggerMessage.Define<string, int>(
        LogLevel.Information, new EventId(1101, "ObservedRequest"),
        "API request correlation {CorrelationId} status {Status}");

    public async Task InvokeAsync(HttpContext context)
    {
        // The host Activity may have accepted a remote traceparent. Start an independent root.
        var previous = Activity.Current;
        Activity.Current = null;
        using var root = Source.StartActivity("http.request", ActivityKind.Server)
            ?? new Activity("http.request").SetIdFormat(ActivityIdFormat.W3C).Start();
        var correlation = root.TraceId.ToString();
        context.Items[TraceKey] = correlation;
        var started = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        finally
        {
            var method = context.Request.Method switch
            {
                "GET" or "HEAD" or "POST" or "PUT" or "PATCH" or "DELETE" or "OPTIONS" => context.Request.Method,
                _ => "OTHER"
            };
            var template = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
            var route = template is { Length: > 0 and <= 200 } && !template.AsSpan().ContainsAnyExcept(SafeRouteChars)
                ? template : "unmatched";
            var status = context.Response.StatusCode;
            var tags = new TagList { { "http.request.method", method }, { "http.route", route }, { "http.response.status_code", status } };
            root.SetTag("http.request.method", method);
            root.SetTag("http.route", route);
            root.SetTag("http.response.status_code", status);
            using (Source.StartActivity("application.request", ActivityKind.Internal)) { }
            Requests.Add(1, tags);
            Duration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, tags);
            RequestLog(logger, correlation, status, null);
            Activity.Current = previous;
        }
    }

    // Alfabeto permitido no template de rota (antes um GeneratedRegex; o código gerado pelo
    // RegexGenerator acionava alertas do CodeQL em obj/).
    private static readonly SearchValues<char> SafeRouteChars =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_/{}:.?*=+-");
}
