using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using LabSolos_Server_DotNet8.Middlewares;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Tests.Infrastructure;

namespace Tests.Startup;

public sealed class ObservabilityEndpointValidationTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative/collector")]
    [InlineData("otel-collector:4318")]
    [InlineData("ftp://collector.invalid:4318")]
    [InlineData("http://user:secret@collector.invalid:4318")]
    [InlineData("https://user@collector.invalid:4318")]
    [InlineData("http://collector.invalid:4318/?token=synthetic")]
    [InlineData("https://collector.invalid:4318/#fragment")]
    public void EnabledObservabilityRejectsEndpointsThatAreNotPlainHttp(string? endpoint)
    {
        var configuration = new Dictionary<string, string?> { ["Observability:Enabled"] = "true" };
        if (endpoint is not null)
            configuration["Observability:OtlpEndpoint"] = endpoint;
        using var factory = StartupFactories.WithConfiguration(new UnusedDatabase(), configuration);

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Equal(
            "Observability:OtlpEndpoint must be an HTTP(S) endpoint without credentials or query.",
            exception.Message);
    }
}

[Collection(StartupPostgreSqlGroup.Name)]
public sealed class ObservabilityStartupTests(PostgreSqlContainerFixture database)
{
    private static readonly HttpStatusCode[] HealthStatuses = [HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable];

    [Fact]
    public async Task EnabledObservabilityRegistersExportersAndTracesEachRequest()
    {
        var activities = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ObservabilityMiddleware.SourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Enqueue
        };
        ActivitySource.AddActivityListener(listener);
        await using var factory = StartupFactories.WithConfiguration(database, new Dictionary<string, string?>
        {
            ["Observability:Enabled"] = "true",
            // Porta local fechada: o exportador falha em silêncio e nada sai da máquina.
            ["Observability:OtlpEndpoint"] = "http://127.0.0.1:9/collector/"
        });
        await factory.RecreateDatabaseAsync();

        Assert.NotNull(factory.Services.GetService<TracerProvider>());
        Assert.NotNull(factory.Services.GetService<MeterProvider>());

        using var client = factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative));

        Assert.Contains(response.StatusCode, HealthStatuses);
        var request = Assert.Single(activities, activity =>
            activity.OperationName == "http.request" &&
            Equals(activity.GetTagItem("http.route"), "/health"));
        Assert.Equal((int)response.StatusCode, request.GetTagItem("http.response.status_code"));
        Assert.Equal("GET", request.GetTagItem("http.request.method"));
    }
}
