using System.ComponentModel.DataAnnotations;
using System.Globalization;
using LabSolos_Server_DotNet8.DTOs.Produtos;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabSolos_Server_DotNet8.Controllers
{
    public partial class ProdutosController
    {
        private const int LimiteDeProdutosPorImportacao = 500;
        private const int LimiteDeLinhaDoExcel = 1_048_576;

        [HttpPost("importacao/{tipo}")]
        [Authorize("ApenasAdministradores")]
        [RequestSizeLimit(2 * 1024 * 1024)]
        public async Task<ActionResult> Importar(
            string tipo,
            ImportacaoProdutosDTO importacao,
            [FromServices] ProductCivilDay diaCivil)
        {
            if (!Enum.TryParse<TipoProduto>(tipo, out var categoria) ||
                !string.Equals(tipo, Enum.GetName(categoria), StringComparison.Ordinal))
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Categoria de importação inválida.");
            }

            if (importacao.Linhas is not { Count: > 0 and <= LimiteDeProdutosPorImportacao } linhas)
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest,
                    title: $"Informe de 1 a {LimiteDeProdutosPorImportacao} linhas de dados.");
            }

            var numerosDeLinha = new HashSet<int>();
            var erros = new List<ErroImportacaoProdutoDTO>();
            var confirmacoes = new List<ConfirmacaoValidadeImportacaoDTO>();
            var cadastros = new List<AddProdutoDTO>(linhas.Count);
            var hoje = diaCivil.GetToday();

            foreach (var linha in linhas)
            {
                if (linha is null || linha.Linha is < 2 or > LimiteDeLinhaDoExcel || !numerosDeLinha.Add(linha.Linha))
                {
                    return Problem(statusCode: StatusCodes.Status400BadRequest,
                        title: "O lote contém numeração de linha inválida ou repetida.");
                }

                if (linha.Produto is not { } produto)
                {
                    erros.Add(new(linha.Linha, "nomeProduto", "Informe os dados do material."));
                    continue;
                }

                if (!string.Equals(produto.Tipo, tipo, StringComparison.Ordinal))
                {
                    erros.Add(new(linha.Linha, "tipo", "O material deve pertencer à categoria da aba selecionada."));
                    continue;
                }

                var cadastro = produto.ParaCadastro(categoria);
                var errosDaLinha = ValidarCamposImportados(produto, cadastro, categoria, hoje);
                if (errosDaLinha.Count > 0)
                {
                    erros.AddRange(errosDaLinha.Select(erro =>
                        new ErroImportacaoProdutoDTO(linha.Linha, erro.Key, erro.Value)));
                    continue;
                }

                if (_produtoService.AvaliarConfirmacaoValidade(cadastro) is { } confirmacao)
                {
                    confirmacoes.Add(new(linha.Linha,
                        confirmacao.DataValidade.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                    continue;
                }

                cadastros.Add(cadastro);
            }

            if (erros.Count > 0)
            {
                return BadRequest(new ProblemDetails
                {
                    Title = "Corrija os dados indicados antes de importar a planilha.",
                    Extensions = { ["erros"] = erros }
                });
            }

            if (confirmacoes.Count > 0)
            {
                return Conflict(new ProblemDetails
                {
                    Title = "Confirme as datas de validade dos químicos vencidos.",
                    Extensions = { ["confirmacoes"] = confirmacoes }
                });
            }

            var produtos = cadastros.Select(cadastro => MapearProdutoParaCadastro(categoria, cadastro)).ToArray();
            var repositorio = _uow.ProdutoRepository;

            foreach (var produto in produtos)
            {
                repositorio.Criar(produto);
            }

            await _uow.CommitAsync();

            return StatusCode(StatusCodes.Status201Created, new { cadastrados = produtos.Length });
        }

        private Dictionary<string, string> ValidarCamposImportados(
            ProdutoImportadoDTO produto, AddProdutoDTO cadastro, TipoProduto tipo, DateOnly hoje)
        {
            var erros = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var vidraria = tipo == TipoProduto.Vidraria;
            var limiteNome = vidraria ? 50 : 100;
            var limiteQuantidade = tipo switch
            {
                TipoProduto.Vidraria => 10_000f,
                TipoProduto.Outro => 100_000f,
                _ => float.MaxValue
            };

            if (string.IsNullOrWhiteSpace(produto.NomeProduto) || produto.NomeProduto.Length < 3 ||
                produto.NomeProduto.Length > limiteNome || produto.NomeProduto.Contains('\0'))
            {
                erros["nomeProduto"] = $"Informe um nome válido de 3 a {limiteNome} caracteres.";
            }

            if (produto.Fornecedor?.Contains('\0') == true)
                erros["fornecedor"] = "Informe um texto válido.";
            if (produto.LocalizacaoProduto?.Contains('\0') == true)
                erros["localizacaoProduto"] = "Informe um texto válido.";

            if (!QuantidadeValida(produto.Quantidade, vidraria ? 0 : 1, limiteQuantidade, vidraria))
                erros["quantidade"] = "Informe uma quantidade inteira dentro dos limites da categoria.";
            if (!QuantidadeValida(produto.QuantidadeMinima, 0, limiteQuantidade, vidraria))
                erros["quantidadeMinima"] = "Informe uma quantidade mínima inteira dentro dos limites da categoria.";

            ValidarCamposDaCategoria(cadastro, tipo, hoje, erros);

            var validacoesDoDto = new List<ValidationResult>();
            Validator.TryValidateObject(cadastro, new ValidationContext(cadastro), validacoesDoDto,
                validateAllProperties: true);
            foreach (var erro in validacoesDoDto)
            {
                foreach (var membro in erro.MemberNames.DefaultIfEmpty("produto"))
                    erros.TryAdd(membro, erro.ErrorMessage ?? "Verifique o valor informado.");
            }

            var resultado = _produtoService.ValidarEstruturaProduto(cadastro);
            if (resultado.ErrosPorCampo is { } errosPorCampo)
            {
                foreach (var (campo, mensagens) in errosPorCampo)
                    erros.TryAdd(campo, mensagens[0]);
            }
            else if (!resultado.Validado && erros.Count == 0)
            {
                erros["produto"] = resultado.Mensagem;
            }

            return erros;
        }

        private static void ValidarCamposDaCategoria(
            AddProdutoDTO cadastro, TipoProduto tipo, DateOnly hoje, Dictionary<string, string> erros)
        {
            if (tipo == TipoProduto.Vidraria)
            {
                if (cadastro.Capacidade is not (> 0 and <= 100_000))
                    erros["capacidade"] = "Informe uma capacidade maior que zero e de até 100.000 ml.";
                if (!OpcaoValida<FormatoVidraria>(cadastro.Formato))
                    erros["formato"] = "Informe uma categoria de vidraria válida.";
                if (!OpcaoValida<MaterialVidraria>(cadastro.Material))
                    erros["material"] = "Informe um material de vidraria válido.";
                return;
            }

            if (!TentarLerDataCivil(cadastro.DataFabricacao, out _))
                erros["dataFabricacao"] = "Informe uma data de fabricação válida.";
            if (!TentarLerDataCivil(cadastro.DataValidade, out var validade))
                erros["dataValidade"] = "Informe uma data de validade válida.";
            else if (tipo == TipoProduto.Outro && validade < hoje)
                erros["dataValidade"] = "A validade não pode ser anterior à data atual.";

            if (tipo == TipoProduto.Quimico)
            {
                if (string.IsNullOrWhiteSpace(cadastro.FormulaQuimica))
                    erros["formulaQuimica"] = "Informe a fórmula química.";
                if (!OpcaoValida<UnidadeMedida>(cadastro.UnidadeMedida))
                    erros["unidadeMedida"] = "Informe uma unidade de medida válida.";
            }
        }

        private static bool TentarLerDataCivil(string? valor, out DateOnly data) =>
            DateOnly.TryParseExact(valor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out data);

        private static bool QuantidadeValida(float? valor, float menor, float maior, bool opcional) =>
            valor is { } quantidade ? quantidade >= menor && quantidade <= maior && float.IsInteger(quantidade) : opcional;

        private static bool OpcaoValida<TEnum>(string? opcao) where TEnum : struct, Enum =>
            Enum.TryParse<TEnum>(opcao, ignoreCase: true, out var valor) &&
            string.Equals(Enum.GetName(valor), opcao, StringComparison.OrdinalIgnoreCase);

        private Produto MapearProdutoParaCadastro(TipoProduto tipo, AddProdutoDTO cadastro) => tipo switch
        {
            TipoProduto.Quimico => _mapper.Map<Quimico>(cadastro),
            TipoProduto.Vidraria => _mapper.Map<Vidraria>(cadastro),
            _ => _mapper.Map<Produto>(cadastro)
        };
    }
}
