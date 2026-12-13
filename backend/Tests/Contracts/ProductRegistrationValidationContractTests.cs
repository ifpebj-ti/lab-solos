using System.ComponentModel.DataAnnotations;
using LabSolos_Server_DotNet8.DTOs.Produtos;

namespace Tests.Contracts;

public sealed class ProductRegistrationValidationContractTests
{
    [Theory]
    [InlineData("H₂SO₄")]
    [InlineData("C6H12O6")]
    [InlineData("(NH4)2SO4 + H2O, 2-Me.")]
    [InlineData("")]
    [InlineData(null)]
    public void ChemicalFormulaAcceptsSubscriptsSafePunctuationAndAbsence(string? formula)
    {
        var dto = Chemical();
        dto.FormulaQuimica = formula;

        Assert.Empty(Validate(dto));
    }

    [Theory]
    [InlineData("H2O<script>")]
    [InlineData("H2O;DROP")]
    [InlineData("NaCl²")]
    public void ChemicalFormulaRejectsCharactersOutsideTheAllowedSet(string formula)
    {
        var dto = Chemical();
        dto.FormulaQuimica = formula;

        Assert.Equal(["formulaQuimica"], SingleMemberNames(dto));
    }

    [Fact]
    public void ChemicalFormulaRejectsMoreThanFiftyCharactersEvenWhenAllAreValid()
    {
        var dto = Chemical();
        dto.FormulaQuimica = new string('C', 50);
        Assert.Empty(Validate(dto));

        dto.FormulaQuimica = new string('C', 51);
        Assert.Equal(["formulaQuimica"], SingleMemberNames(dto));
    }

    [Theory]
    [InlineData("0.001")]
    [InlineData("10000")]
    [InlineData("98.079")]
    public void MolecularWeightAcceptsTheDocumentedRangeAndScale(string value)
    {
        var dto = Chemical();
        dto.PesoMolecular = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Empty(Validate(dto));
    }

    [Theory]
    [InlineData("0.0009")]
    [InlineData("10000.001")]
    [InlineData("98.0791")]
    [InlineData("-1")]
    public void MolecularWeightRejectsOutOfRangeOrMoreThanThreeDecimals(string value)
    {
        var dto = Chemical();
        dto.PesoMolecular = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(["pesoMolecular"], SingleMemberNames(dto));
    }

    [Theory]
    [InlineData("31/12/2027")]
    [InlineData("2027-02-30")]
    [InlineData("2027-1-5")]
    public void ConfirmedExpiryMustUseTheIsoCalendarDate(string value)
    {
        var dto = Chemical();
        dto.DataValidadeConfirmada = value;

        Assert.Equal(["dataValidadeConfirmada"], SingleMemberNames(dto));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ConfirmedExpiryIsOptional(string? value)
    {
        var dto = Chemical();
        dto.DataValidadeConfirmada = value;

        Assert.Empty(Validate(dto));
    }

    [Fact]
    public void ChemicalValidationReportsEveryInvalidFieldTogether()
    {
        var dto = Chemical();
        dto.Tipo = "quimico";
        dto.FormulaQuimica = "H2O$";
        dto.PesoMolecular = 0m;
        dto.DataValidadeConfirmada = "amanhã";

        var members = Validate(dto).SelectMany(result => result.MemberNames).ToArray();

        Assert.Equal(["formulaQuimica", "pesoMolecular", "dataValidadeConfirmada"], members);
    }

    [Theory]
    [InlineData("Vidraria")]
    [InlineData("Outro")]
    [InlineData("TipoInexistente")]
    [InlineData("")]
    public void ChemicalRulesDoNotApplyToOtherOrUnknownTypes(string tipo)
    {
        var dto = Chemical();
        dto.Tipo = tipo;
        dto.FormulaQuimica = "<não é fórmula>";
        dto.PesoMolecular = 0m;
        dto.DataValidadeConfirmada = "31/12/2027";

        Assert.Empty(Validate(dto));
    }

    private static AddProdutoDTO Chemical() => new()
    {
        NomeProduto = "Ácido sulfúrico",
        Tipo = "Quimico",
        Quantidade = 1,
        QuantidadeMinima = 0,
        DataValidadeConfirmada = "2027-12-31"
    };

    private static List<ValidationResult> Validate(AddProdutoDTO dto)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(dto, new ValidationContext(dto), results, validateAllProperties: true);
        return results;
    }

    private static string[] SingleMemberNames(AddProdutoDTO dto) =>
        Assert.Single(Validate(dto)).MemberNames.ToArray();
}
