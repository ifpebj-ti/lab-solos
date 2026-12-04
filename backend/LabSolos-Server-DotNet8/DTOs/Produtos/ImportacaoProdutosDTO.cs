using LabSolos_Server_DotNet8.Enums;

namespace LabSolos_Server_DotNet8.DTOs.Produtos;

public sealed record ImportacaoProdutosDTO(IReadOnlyList<LinhaImportacaoProdutoDTO?>? Linhas);

public sealed record LinhaImportacaoProdutoDTO(int Linha, ProdutoImportadoDTO? Produto);

public sealed class ProdutoImportadoDTO
{
    public string? Tipo { get; init; }
    public string? NomeProduto { get; init; }
    public string? Fornecedor { get; init; }
    public float? Quantidade { get; init; }
    public float? QuantidadeMinima { get; init; }
    public string? LocalizacaoProduto { get; init; }
    public string? DataFabricacao { get; init; }
    public string? DataValidade { get; init; }
    public string? DataValidadeConfirmada { get; init; }
    public string? UnidadeMedida { get; init; }
    public string? Grupo { get; init; }
    public string? FormulaQuimica { get; init; }
    public decimal? PesoMolecular { get; init; }
    public string? Formato { get; init; }
    public string? Material { get; init; }
    public float? Capacidade { get; init; }
    public bool? Graduada { get; init; }

    internal AddProdutoDTO ParaCadastro(TipoProduto tipo)
    {
        var cadastro = new AddProdutoDTO
        {
            Tipo = tipo.ToString(),
            NomeProduto = NomeProduto ?? string.Empty,
            Fornecedor = Fornecedor,
            Quantidade = Quantidade ?? 0,
            QuantidadeMinima = QuantidadeMinima ?? 0,
            LocalizacaoProduto = LocalizacaoProduto,
            UnidadeMedida = nameof(Enums.UnidadeMedida.Indefinido)
        };

        if (tipo == TipoProduto.Vidraria)
        {
            cadastro.Formato = string.IsNullOrWhiteSpace(Formato) ? nameof(FormatoVidraria.Indefinido) : Formato;
            cadastro.Material = string.IsNullOrWhiteSpace(Material) ? nameof(MaterialVidraria.Indefinido) : Material;
            cadastro.Capacidade = Capacidade;
            cadastro.Graduada = Graduada;
            return cadastro;
        }

        cadastro.DataFabricacao = DataFabricacao;
        cadastro.DataValidade = DataValidade;
        if (tipo == TipoProduto.Quimico)
        {
            cadastro.UnidadeMedida = UnidadeMedida switch
            {
                "Metro_cubico" => nameof(Enums.UnidadeMedida.MetroCubico),
                "Centimetro_cubico" => nameof(Enums.UnidadeMedida.CentimetroCubico),
                _ => UnidadeMedida
            };
            cadastro.Grupo = Grupo;
            cadastro.FormulaQuimica = FormulaQuimica;
            cadastro.PesoMolecular = PesoMolecular;
            cadastro.DataValidadeConfirmada = DataValidadeConfirmada;
        }

        return cadastro;
    }
}

public sealed record ErroImportacaoProdutoDTO(int Linha, string Campo, string Mensagem);

public sealed record ConfirmacaoValidadeImportacaoDTO(int Linha, string DataValidade);
