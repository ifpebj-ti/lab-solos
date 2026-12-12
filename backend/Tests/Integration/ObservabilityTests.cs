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
using Microsoft.Extensions.Configuration;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Tests.Integration;

public sealed class ObservabilityTests
{
    [Theory]
    [InlineData("http://otel-collector:4318", "metrics", "http://otel-collector:4318/v1/metrics")]
    [InlineData("http://otel-collector:4318/collector/", "traces", "http://otel-collector:4318/collector/v1/traces")]
    [InlineData("http://otel-collector:4318", "logs", "http://otel-collector:4318/v1/logs")]
    public void OtlpSignalEndpointAppendsTheSignalPath(string baseAddress, string signal, string expected)
    {
        Assert.Equal(new Uri(expected), Program.BuildOtlpSignalEndpoint(new Uri(baseAddress), signal));
    }

    [Fact]
    public void OtlpSignalEndpointRejectsUnknownSignals()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Program.BuildOtlpSignalEndpoint(new Uri("http://otel-collector:4318"), "profiles"));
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

    private static IConfiguration ObservabilityConfiguration(string endpoint, string? logsEnabled = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Observability:Enabled"] = "true",
            ["Observability:OtlpEndpoint"] = endpoint
        };
        if (logsEnabled is not null)
            values["Observability:Logs:Enabled"] = logsEnabled;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static IHost BuildObservabilityHost(IConfiguration configuration) =>
        new HostBuilder()
            .ConfigureServices((_, services) => services.AddLogging(logging =>
                Program.ConfigureObservability(services, logging, configuration)))
            .Build();

    [Theory]
    [InlineData(null, true)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void LogsProviderIsRegisteredOnlyWhenLogsAreEnabled(string? flag, bool expected)
    {
        using var host = BuildObservabilityHost(ObservabilityConfiguration("http://127.0.0.1:9", flag));

        var registered = host.Services.GetServices<ILoggerProvider>().OfType<OpenTelemetryLoggerProvider>().Any();

        Assert.Equal(expected, registered);
    }

    [Fact]
    public void ResourceNamesTheBackendService()
    {
        using var host = BuildObservabilityHost(ObservabilityConfiguration("http://127.0.0.1:9"));

        var resources = new[]
        {
            host.Services.GetRequiredService<TracerProvider>().GetResource(),
            host.Services.GetRequiredService<MeterProvider>().GetResource(),
            host.Services.GetServices<ILoggerProvider>().OfType<OpenTelemetryLoggerProvider>().Single().GetResource()
        };

        Assert.All(resources, resource => Assert.Contains(
            resource.Attributes, attribute => attribute.Key == "service.name" && Equals(attribute.Value, "labon-backend")));
    }

    [Fact]
    public async Task DurationHistogramExportsSecondBucketsInsteadOfDefaults()
    {
        // Porta livre escolhida pelo sistema, para o teste não colidir com outro processo na CI.
        int port;
        using (var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var received = new ConcurrentBag<(string Path, byte[] Body)>();
        var pump = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                // listener.Stop() encerra a espera com uma destas exceções.
                try { context = await listener.GetContextAsync(); }
                catch (HttpListenerException) { return; }
                catch (ObjectDisposedException) { return; }
                using var buffer = new MemoryStream();
                await context.Request.InputStream.CopyToAsync(buffer);
                received.Add((context.Request.Url!.AbsolutePath, buffer.ToArray()));
                context.Response.StatusCode = 200;
                context.Response.Close();
            }
        });

        using var observability = BuildObservabilityHost(ObservabilityConfiguration($"http://127.0.0.1:{port}", "false"));
        await observability.StartAsync();
        using var web = await new HostBuilder()
            .ConfigureWebHost(builder => builder.UseTestServer().Configure(app =>
            {
                app.UseMiddleware<ObservabilityMiddleware>();
                app.Run(context => Task.CompletedTask);
            }))
            .StartAsync();
        using var response = await web.GetTestClient().GetAsync("/api/synthetic");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.True(observability.Services.GetRequiredService<MeterProvider>().ForceFlush(5000));
        listener.Stop();
        await pump;

        double[] expected = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 0.75, 1, 1.5, 2.5, 5, 10];
        var packed = expected.SelectMany(BitConverter.GetBytes).ToArray();
        var metrics = Assert.Single(received, request => request.Path == "/v1/metrics").Body;
        Assert.True(IndexOf(metrics, packed) >= 0, "labon.http.duration must export the explicit second-based bounds.");
        await observability.StopAsync();
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
            if (haystack.AsSpan(i, needle.Length).SequenceEqual(needle)) return i;
        return -1;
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
