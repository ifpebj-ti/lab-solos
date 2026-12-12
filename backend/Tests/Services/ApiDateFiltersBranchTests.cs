using LabSolos_Server_DotNet8.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

namespace Tests.Services;

/// <summary>
/// Sintaxe aceita pelos filtros de data da API e o binder que os aplica à query string.
/// </summary>
public sealed class ApiDateFiltersBranchTests
{
    private static readonly EmptyModelMetadataProvider SharedMetadata = new();

    [Theory]
    [InlineData("2026-01-01T10:00:00")]
    [InlineData("x026-01-01T10:00:00Z")]
    [InlineData("2026x01-01T10:00:00Z")]
    [InlineData("2026-x1-01T10:00:00Z")]
    [InlineData("2026-01x01T10:00:00Z")]
    [InlineData("2026-01-x1T10:00:00Z")]
    [InlineData("2026-01-01x10:00:00Z")]
    [InlineData("2026-01-01Tx0:00:00Z")]
    [InlineData("2026-01-01T10x00:00Z")]
    [InlineData("2026-01-01T10:x0:00Z")]
    [InlineData("2026-01-01T10:00x00Z")]
    [InlineData("2026-01-01T10:00:x0Z")]
    [InlineData("2026-01-01T10:00:00.Z")]
    [InlineData("2026-01-01T10:00:00.12345678Z")]
    [InlineData("2026-01-01T10:00:00ZZ")]
    [InlineData("2026-01-01T10:00:00+0300")]
    [InlineData("2026-01-01T10:00:00*03:00")]
    [InlineData("2026-01-01T10:00:00+x3:00")]
    [InlineData("2026-01-01T10:00:00+03x00")]
    [InlineData("2026-01-01T10:00:00+03:x0")]
    [InlineData("2026-02-30T10:00:00Z")]
    public void MalformedInstantsAreRejected(string value)
    {
        Assert.False(ApiDateFilters.TryParse(value, TimeZoneInfo.Utc, out var utc));
        Assert.Equal(default, utc);
    }

    [Theory]
    [InlineData("2026-01-01T10:00:00.1234567Z", "2026-01-01T10:00:00.1234567")]
    [InlineData("2026-01-01T10:00:00-03:00", "2026-01-01T13:00:00.0000000")]
    [InlineData("2026-01-01T10:00:00.5+01:30", "2026-01-01T08:30:00.5000000")]
    public void IsoInstantsWithZoneAreConvertedToUtc(string value, string expectedUtc)
    {
        Assert.True(ApiDateFilters.TryParse(value, TimeZoneInfo.Utc, out var utc));
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
        Assert.Equal(expectedUtc, utc.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(typeof(DateTime), true)]
    [InlineData(typeof(DateTime?), true)]
    [InlineData(typeof(string), false)]
    public void ProviderBindsOnlyDatesFromAnySourceThatAcceptsQueryValues(Type modelType, bool expected)
    {
        var provider = new ApiDateFilterBinderProvider();

        Assert.Equal(expected, provider.GetBinder(new ProviderContext(modelType, bindingSource: null)) is not null);
        Assert.Equal(expected, provider.GetBinder(new ProviderContext(modelType, BindingSource.Query)) is not null);
        Assert.Null(provider.GetBinder(new ProviderContext(modelType, BindingSource.Body)));
    }

    [Fact]
    public void ProviderRequiresAContext()
    {
        Assert.Throws<ArgumentNullException>(() => new ApiDateFilterBinderProvider().GetBinder(null!));
    }

    [Fact]
    public async Task MissingValueLeavesTheModelUnbound()
    {
        var context = await BindAsync(StringValues.Empty, configuredZone: null);

        Assert.False(context.Result.IsModelSet);
        Assert.True(context.ModelState.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2026-01-01", "2026-01-02")]
    public async Task EmptyOrRepeatedValuesAreRejected(params string[] values)
    {
        var context = await BindAsync(new StringValues(values), configuredZone: null);

        Assert.False(context.Result.IsModelSet);
        Assert.False(context.ModelState.IsValid);
    }

    [Theory]
    [InlineData(null, "2026-01-01T03:00:00")]
    [InlineData("UTC", "2026-01-01T00:00:00")]
    public async Task CivilDatesUseTheConfiguredZoneOrTheDefaultOne(string? zone, string expectedUtc)
    {
        var context = await BindAsync(new StringValues("2026-01-01"), zone);

        Assert.True(context.Result.IsModelSet);
        var utc = Assert.IsType<DateTime>(context.Result.Model);
        Assert.Equal(expectedUtc, utc.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task UnparseableValueAddsAModelError()
    {
        var context = await BindAsync(new StringValues("01/01/2026"), configuredZone: "UTC");

        Assert.False(context.Result.IsModelSet);
        Assert.False(context.ModelState.IsValid);
    }

    private static async Task<ModelBindingContext> BindAsync(StringValues values, string? configuredZone)
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Products:TimeZone"] = configuredZone })
                .Build())
            .BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services };
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var metadata = SharedMetadata.GetMetadataForType(typeof(DateTime?));
        var bindingContext = DefaultModelBindingContext.CreateBindingContext(
            actionContext,
            new SingleValueProvider("dataInicio", values),
            metadata,
            new BindingInfo { BindingSource = BindingSource.Query },
            "dataInicio");
        var binder = new ApiDateFilterBinderProvider().GetBinder(new ProviderContext(typeof(DateTime?), BindingSource.Query))!;

        await binder.BindModelAsync(bindingContext);
        return bindingContext;
    }

    private sealed class ProviderContext(Type modelType, BindingSource? bindingSource) : ModelBinderProviderContext
    {
        public override BindingInfo BindingInfo { get; } = new() { BindingSource = bindingSource };

        public override ModelMetadata Metadata { get; } = SharedMetadata.GetMetadataForType(modelType);

        public override IModelMetadataProvider MetadataProvider => SharedMetadata;

        public override IModelBinder CreateBinder(ModelMetadata metadata) => throw new NotSupportedException();
    }

    private sealed class SingleValueProvider(string name, StringValues values) : IValueProvider
    {
        public bool ContainsPrefix(string prefix) => string.Equals(prefix, name, StringComparison.Ordinal);

        public ValueProviderResult GetValue(string key) =>
            string.Equals(key, name, StringComparison.Ordinal) && values.Count > 0
                ? new ValueProviderResult(values)
                : ValueProviderResult.None;
    }
}
