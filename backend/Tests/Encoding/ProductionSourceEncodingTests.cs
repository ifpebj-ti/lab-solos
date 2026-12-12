namespace Tests.EncodingRegression;

public sealed class ProductionSourceEncodingTests
{
    private const string ProductionProject = "LabSolos-Server-DotNet8";

    [Fact]
    public void ProductionCSharpSourcesHaveNoDoubleEncodedText()
    {
        var projectDirectory = DoubleEncodingDetector.LocateBackendProject(ProductionProject);

        var findings = DoubleEncodingDetector.FindInSources(projectDirectory, "*.cs");

        Assert.True(
            findings.Count == 0,
            $"Texto com dupla codificação UTF-8 em {ProductionProject}:{Environment.NewLine}" +
            string.Join(Environment.NewLine, findings));
    }

    [Fact]
    public void ScanCoversTheProductionProjectSources()
    {
        var projectDirectory = DoubleEncodingDetector.LocateBackendProject(ProductionProject);

        Assert.True(File.Exists(Path.Combine(projectDirectory, "Controllers", "EmailController.cs")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "Services", "Security", "CredentialService.cs")));
    }

    [Theory]
    [InlineData("Usu\u00C3\u00A1rio")] // "Usuário"
    [InlineData("N\u00C3\u00A3o encontrado")] // "Não encontrado"
    [InlineData("instru\u00C3\u00A7\u00C3\u00B5es")] // "instruções"
    [InlineData("\u00C3\u2030 obrigat\u00C3\u00B3rio")] // "É obrigatório" lido como Windows-1252
    [InlineData("n\u00C2\u00BA 3")] // "nº 3"
    public void DetectorFlagsDoubleEncodedPortuguese(string text)
    {
        Assert.True(DoubleEncodingDetector.ContainsDoubleEncoding(text));
    }

    [Theory]
    [InlineData("Usuário")]
    [InlineData("Não foi possível redefinir a senha.")]
    [InlineData("NÃO ENCONTRADO")]
    [InlineData("SÃO PAULO")]
    [InlineData("Â")]
    [InlineData("")]
    public void DetectorAcceptsCorrectlyEncodedPortuguese(string text)
    {
        Assert.False(DoubleEncodingDetector.ContainsDoubleEncoding(text));
    }

    [Fact]
    public void ScanReportsFileAndLineOfEachOccurrence()
    {
        var root = Directory.CreateTempSubdirectory("encoding-scan-");
        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "Controllers"));
            Directory.CreateDirectory(Path.Combine(root.FullName, "obj"));
            File.WriteAllText(
                Path.Combine(root.FullName, "Controllers", "Sample.cs"),
                "// ok\r\nvar name = \"Usu\u00C3\u00A1rio\";\r\n");
            File.WriteAllText(
                Path.Combine(root.FullName, "obj", "Generated.cs"),
                "var ignored = \"Usu\u00C3\u00A1rio\";\n");

            var findings = DoubleEncodingDetector.FindInSources(root.FullName, "*.cs");

            var finding = Assert.Single(findings);
            Assert.StartsWith("Controllers/Sample.cs:2: ", finding, StringComparison.Ordinal);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
