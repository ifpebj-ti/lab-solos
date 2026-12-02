using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using LabSolos_Server_DotNet8.Middlewares;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Tests.Integration;

public sealed class ObservabilityTests
{
    [Theory]
    [InlineData("http://otel-collector:4318", "metrics", "http://otel-collector:4318/v1/metrics")]
    [InlineData("http://otel-collector:4318/collector/", "traces", "http://otel-collector:4318/collector/v1/traces")]
    public void OtlpSignalEndpointAppendsTheSignalPath(string baseAddress, string signal, string expected)
    {
        Assert.Equal(new Uri(expected), Program.BuildOtlpSignalEndpoint(new Uri(baseAddress), signal));
    }

    [Fact]
    public void OtlpSignalEndpointRejectsUnknownSignals()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Program.BuildOtlpSignalEndpoint(new Uri("http://otel-collector:4318"), "logs"));
    }

    [Fact]
    public async Task CorrelationAndTelemetryUseServerRootAndOnlyAllowlistedAttributes()
    {
        var activities = new ConcurrentBag<Activity>();
        var measurements = new ConcurrentBag<(string Name, object? Value, KeyValuePair<string, object?>[] Tags)>();
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ObservabilityMiddleware.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => activities.Add(activity)
        };
        ActivitySource.AddActivityListener(activityListener);

        using var meterListener = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == ObservabilityMiddleware.SourceName)
                    listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            measurements.Add((instrument.Name, value, tags.ToArray())));
        meterListener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
            measurements.Add((instrument.Name, value, tags.ToArray())));
        meterListener.Start();

        var logs = new ConcurrentQueue<string>();
        using var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddLogging(logging => logging.AddProvider(new CapturingLoggerProvider(logs)));
                })
                .Configure(app =>
                {
                    app.UseRouting();
                    app.UseMiddleware<ObservabilityMiddleware>();
                    app.UseMiddleware<ApiErrorContractMiddleware>();
                    app.UseEndpoints(endpoints => endpoints.MapGet("/api/synthetic/{id}", (string id, HttpContext context) =>
                    {
                        Assert.Equal("secret-value", id);
                        context.Response.StatusCode = StatusCodes.Status409Conflict;
                        return Task.CompletedTask;
                    }));
                }))
            .StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/synthetic/secret-value");
        request.Headers.TryAddWithoutValidation("traceparent",
            "00-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa-bbbbbbbbbbbbbbbb-01");
        using var response = await host.GetTestClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        var correlation = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        Assert.Matches("^[0-9a-f]{32}$", correlation);
        Assert.Equal(correlation, problem.RootElement.GetProperty("correlationId").GetString());
        var exported = Assert.Single(activities, activity => activity.OperationName == "http.request");
        Assert.Equal(correlation, exported.TraceId.ToString());
        Assert.Null(exported.ParentId);
        Assert.Equal("GET", exported.GetTagItem("http.request.method"));
        Assert.Equal("/api/synthetic/{id}", exported.GetTagItem("http.route"));
        Assert.Equal(StatusCodes.Status409Conflict, exported.GetTagItem("http.response.status_code"));
        Assert.DoesNotContain(exported.TagObjects, tag => tag.Key.Contains("url", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(exported.TagObjects, tag => tag.Key.Contains("user", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(2, measurements.Count);
        foreach (var measurement in measurements)
        {
            var tags = measurement.Tags.ToDictionary(tag => tag.Key, tag => tag.Value);
            Assert.Equal("GET", tags["http.request.method"]);
            Assert.Equal("/api/synthetic/{id}", tags["http.route"]);
            Assert.Equal(StatusCodes.Status409Conflict, tags["http.response.status_code"]);
            Assert.DoesNotContain(measurement.Tags, tag => tag.Key.Contains("url", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(measurement.Tags, tag => tag.Key.Contains("query", StringComparison.OrdinalIgnoreCase));
        }

        Assert.Equal(2, logs.Count);
        Assert.All(logs, message => Assert.Contains(correlation, message, StringComparison.Ordinal));
        Assert.DoesNotContain(logs, message => message.Contains("secret-value", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RequestContractSurvivesWhenOtlpCollectorIsUnavailable()
    {
        using var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services => services.AddOpenTelemetry()
                    .WithTracing(tracing => tracing.AddSource(ObservabilityMiddleware.SourceName)
                        .AddOtlpExporter(options =>
                        {
                            options.Endpoint = new Uri("http://127.0.0.1:1");
                            options.Protocol = OtlpExportProtocol.HttpProtobuf;
                            options.TimeoutMilliseconds = 250;
                        }))
                    .WithMetrics(metrics => metrics.AddMeter(ObservabilityMiddleware.SourceName)
                        .AddOtlpExporter(options =>
                        {
                            options.Endpoint = new Uri("http://127.0.0.1:1");
                            options.Protocol = OtlpExportProtocol.HttpProtobuf;
                            options.TimeoutMilliseconds = 250;
                        })))
                .Configure(app =>
                {
                    app.UseMiddleware<ObservabilityMiddleware>();
                    app.UseMiddleware<ApiErrorContractMiddleware>();
                    app.Run(async context =>
                    {
                        context.Response.StatusCode = StatusCodes.Status200OK;
                        await context.Response.WriteAsync("healthy");
                    });
                }))
            .StartAsync();

        using var response = await host.GetTestClient().GetAsync("/api/System/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("healthy", await response.Content.ReadAsStringAsync());
        Assert.Matches("^[0-9a-f]{32}$", Assert.Single(response.Headers.GetValues("X-Correlation-ID")));
        await host.StopAsync();
    }

    private sealed class CapturingLoggerProvider(ConcurrentQueue<string> entries) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) =>
            categoryName is var category && (category == typeof(ObservabilityMiddleware).FullName ||
                category == typeof(ApiErrorContractMiddleware).FullName)
                ? new CapturingLogger(entries)
                : NullLogger.Instance;
        public void Dispose() { }
    }

    private sealed class CapturingLogger(ConcurrentQueue<string> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => entries.Enqueue(formatter(state, exception));
    }
}
