using System.ComponentModel.DataAnnotations;
using LabSolos_Server_DotNet8.DTOs.Auditoria;

namespace Tests.Contracts;

public sealed class AuditFilterValidationContractTests
{
    private static readonly DateTime Start = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void EmptyFilterIsValid() => Assert.Empty(Validate(new FiltroAuditoriaDTO()));

    [Fact]
    public void FullyPopulatedFilterAtTheLimitsIsValid()
    {
        var filter = new FiltroAuditoriaDTO
        {
            DataInicio = Start,
            DataFim = Start.AddTicks(1),
            UsuarioId = 1,
            EnderecoIP = new string('f', 45),
            Recurso = new string('r', 100)
        };

        Assert.Empty(Validate(filter));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void IntervalEndMustBeAfterItsStart(int daysBeforeStart)
    {
        var filter = new FiltroAuditoriaDTO { DataInicio = Start, DataFim = Start.AddDays(-daysBeforeStart) };

        Assert.Equal(["dataFim"], MemberNames(filter));
    }

    [Theory]
    [InlineData(null, "2026-12-01")]
    [InlineData("2026-12-01", null)]
    public void OpenIntervalsAreAccepted(string? start, string? end)
    {
        var filter = new FiltroAuditoriaDTO
        {
            DataInicio = start is null ? null : DateTime.Parse(start, System.Globalization.CultureInfo.InvariantCulture),
            DataFim = end is null ? null : DateTime.Parse(end, System.Globalization.CultureInfo.InvariantCulture)
        };

        Assert.Empty(Validate(filter));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-7)]
    public void UserIdentifierMustBePositive(int userId) =>
        Assert.Equal(["usuarioId"], MemberNames(new FiltroAuditoriaDTO { UsuarioId = userId }));

    [Fact]
    public void OriginFilterIsLimitedToTheLongestIpAddress() =>
        Assert.Equal(["enderecoIP"], MemberNames(new FiltroAuditoriaDTO { EnderecoIP = new string('f', 46) }));

    [Fact]
    public void ResourceFilterIsLimitedToOneHundredCharacters() =>
        Assert.Equal(["recurso"], MemberNames(new FiltroAuditoriaDTO { Recurso = new string('r', 101) }));

    [Fact]
    public void EveryInvalidFieldIsReportedTogether()
    {
        var filter = new FiltroAuditoriaDTO
        {
            DataInicio = Start,
            DataFim = Start,
            UsuarioId = -1,
            EnderecoIP = new string('f', 46),
            Recurso = new string('r', 101)
        };

        Assert.Equal(["dataFim", "usuarioId", "enderecoIP", "recurso"], MemberNames(filter));
    }

    private static List<ValidationResult> Validate(FiltroAuditoriaDTO filter)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(filter, new ValidationContext(filter), results, validateAllProperties: true);
        return results;
    }

    private static string[] MemberNames(FiltroAuditoriaDTO filter) =>
        Validate(filter).SelectMany(result => result.MemberNames).ToArray();
}
