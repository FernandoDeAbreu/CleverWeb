using CleverWeb.Features.Caixa.ViewModels;
using CleverWeb.Features.Contribuicao.ViewModels;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Globalization;
using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Data.Reports
{
    public class RelatorioTemploCentralMovimentoCaixa : IDocument
    {
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");
        private readonly RelatorioMovimentoCaixaViewModel _relatorio;
        private readonly string _tenantName;
        private readonly string _tenantAddress;
        private readonly string _pastorName;

        public RelatorioTemploCentralMovimentoCaixa(RelatorioMovimentoCaixaViewModel relatorio, string tenantName, string tenantAddress, string pastorName)
        {
            _relatorio = relatorio;
            _tenantName = tenantName;
            _tenantAddress = tenantAddress;
            _pastorName = pastorName;
        }

        public DocumentMetadata GetMetadata() => DocumentMetadata.Default;

        public void Compose(IDocumentContainer container)
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(x => x.FontSize(12));
                page.Header().Element(ComposeHeader);
                page.Content().Element(ComposeContent);
                page.Footer().Element(ComposeFooter);
            });
        }

        private void ComposeHeader(IContainer container)
        {
            var caixa = _relatorio.Caixa;
            container.Border(0.5f).Column(coluna =>
            {
                coluna.Item().PaddingHorizontal(8).PaddingVertical(7).Row(linha =>
                {
                    linha.ConstantItem(54).Height(56).AlignCenter().AlignMiddle().Image(LogosInstitucionais.Comadesma).FitArea();
                    linha.RelativeItem().AlignMiddle().PaddingHorizontal(8).Column(identidade =>
                    {
                        identidade.Spacing(3);
                        identidade.Item().AlignCenter().Text("IGREJA EVANGÉLICA ASSEMBLEIA DE DEUS - SETA").FontSize(15).Bold();
                        identidade.Item().AlignCenter().Text("BR 222 - Km. 03 - Vila Pregresso II | CEP: 65.930-000 - Açailândia - Maranhão").FontSize(10);
                    });
                    linha.ConstantItem(54).Height(56).AlignCenter().AlignMiddle().Image(LogosInstitucionais.Cgadb).FitArea();
                });

                coluna.Item().BorderTop(0.5f).PaddingHorizontal(8).PaddingVertical(6).Column(dados =>
                {
                    dados.Spacing(3);
                    dados.Item().Text(texto =>
                    {
                        texto.Span("Congregação: ").FontSize(10).FontColor("#53627B");
                        texto.Span(_tenantName).FontSize(16).Bold().FontColor("#17233B");
                    });
                    if (!string.IsNullOrWhiteSpace(_tenantAddress))
                        dados.Item().Text(_tenantAddress).FontSize(10);

                    dados.Item().Text($"Movimento do caixa de {caixa.TipoContribuicao} no período {caixa.DtInicial:dd/MM/yyyy} a {caixa.DtFinal:dd/MM/yyyy}").FontSize(11).SemiBold();
                });
            });
        }

        private void ComposeContent(IContainer container)
        {
            var movimentos = _relatorio.Lista.ToList();
            var entradas = movimentos.Where(item => item.Valor > 0).ToList();
            var saidas = movimentos.Where(item => item.Valor < 0).ToList();

            container.PaddingVertical(12).DefaultTextStyle(style => style.FontSize(10.5f)).Column(coluna =>
            {
                coluna.Spacing(12);
                coluna.Item().EnsureSpace(65).Element(tabela => ComposeEntradas(tabela, entradas));
                coluna.Item().ShowEntire().Element(resumo => ComposeTotaisEntradas(resumo, entradas));
                coluna.Item().EnsureSpace(65).Element(tabela => ComposeSaidas(tabela, saidas));

                if (_relatorio.Caixa.TipoContribuicao != TipoContribuicao.Missão)
                    coluna.Item().ShowEntire().Element(ComposeSaldos);
            });
        }

        private static void ComposeEntradas(IContainer container, IReadOnlyList<MovimentoCaixaViewModel> entradas)
        {
            container.Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(76);
                    columns.RelativeColumn();
                    columns.ConstantColumn(82);
                    columns.ConstantColumn(94);
                });

                table.Header(header =>
                {
                    header.Cell().ColumnSpan(4).Element(celula => FaixaSecao(celula, "#E7F3EC", "#216044")).Text("Entradas").FontSize(13).Bold();
                    header.Cell().Element(CelulaDestaque).Text("Data").Bold();
                    header.Cell().Element(CelulaDestaque).Text("Contribuinte").Bold();
                    header.Cell().Element(CelulaDestaque).Text("Pagto.").Bold();
                    header.Cell().Element(CelulaDestaque).AlignRight().Text("Valor").Bold();
                });

                if (entradas.Count == 0)
                    table.Cell().ColumnSpan(4).Element(Celula).Text("Nenhuma entrada no período.");

                foreach (var item in entradas)
                {
                    var forma = FormaRegistrada(item.FormaPagto);
                    table.Cell().Element(Celula).Text(item.Data.ToString("dd/MM/yyyy", Cultura));
                    table.Cell().Element(Celula).Text(item.Origem);
                    table.Cell().Element(Celula).Text(forma?.ToString() ?? "Não inf.");
                    table.Cell().Element(Celula).AlignRight().Text(Moeda(item.Valor));
                }
            });
        }

        private static void ComposeTotaisEntradas(IContainer container, IReadOnlyList<MovimentoCaixaViewModel> entradas)
        {
            var porForma = entradas.ToLookup(item => FormaRegistrada(item.FormaPagto));
            container.Column(coluna =>
            {
                coluna.Item().PaddingBottom(4).Text("Totais por pagamento").FontSize(13).Bold();
                coluna.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.RelativeColumn();
                        columns.ConstantColumn(94);
                    });

                    foreach (var forma in Enum.GetValues<FormaPagto>())
                        LinhaPorForma(forma.ToString(), porForma[forma].Sum(item => item.Valor));

                    if (porForma.Contains(null))
                        LinhaPorForma("Não informada", porForma[null].Sum(item => item.Valor));

                    table.Cell().Element(CelulaDestaque).Text("Total geral de entradas").Bold();
                    table.Cell().Element(CelulaDestaque).AlignRight().Text(Moeda(entradas.Sum(item => item.Valor))).Bold();

                    void LinhaPorForma(string rotulo, decimal valor)
                    {
                        table.Cell().Element(Celula).Text(rotulo);
                        table.Cell().Element(Celula).AlignRight().Text(Moeda(valor));
                    }
                });
            });
        }

        private static void ComposeSaidas(IContainer container, IReadOnlyList<MovimentoCaixaViewModel> saidas)
        {
            container.Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn();
                    columns.ConstantColumn(94);
                });
                table.Header(header =>
                {
                    header.Cell().ColumnSpan(2).Element(celula => FaixaSecao(celula, "#FAEDE9", "#873A2D")).Text("Despesas e saídas").FontSize(13).Bold();
                    header.Cell().Element(CelulaDestaque).Text("Descrição").Bold();
                    header.Cell().Element(CelulaDestaque).AlignRight().Text("Valor").Bold();
                });

                if (saidas.Count == 0)
                    table.Cell().ColumnSpan(2).Element(Celula).Text("Nenhuma saída no período.");

                foreach (var item in saidas)
                {
                    table.Cell().Element(Celula).Text(item.Descricao);
                    table.Cell().Element(Celula).AlignRight().Text(Moeda(item.Valor));
                }

                table.Cell().Element(CelulaDestaque).Text("Total de saídas").Bold();
                table.Cell().Element(CelulaDestaque).AlignRight().Text(Moeda(saidas.Sum(item => item.Valor))).Bold();
            });
        }

        private void ComposeSaldos(IContainer container)
        {
            var saldos = new[]
            {
                (Rotulo: "Saldo anterior", Valor: _relatorio.Caixa.SaldoAnterior, Fundo: Colors.White),
                (Rotulo: "Saldo atual", Valor: _relatorio.Caixa.SaldoAtual, Fundo: Colors.BlueGrey.Lighten5)
            };

            container.Column(coluna =>
            {
                coluna.Item().PaddingBottom(4).Text("Saldos do caixa").FontSize(13).Bold();
                coluna.Item().Row(linha =>
                {
                    linha.Spacing(8);
                    foreach (var saldo in saldos)
                    {
                        linha.RelativeItem().Background(saldo.Fundo).Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(9).Column(celula =>
                        {
                            celula.Spacing(3);
                            celula.Item().Text(saldo.Rotulo);
                            celula.Item().Text(Moeda(saldo.Valor)).FontSize(15).Bold();
                        });
                    }
                });
            });
        }

        private static IContainer Celula(IContainer container) => container.Border(0.5f).BorderColor(Colors.Grey.Lighten1)
            .PaddingHorizontal(7).PaddingVertical(4);

        private static IContainer CelulaDestaque(IContainer container) => Celula(container.Background(Colors.BlueGrey.Lighten5));

        private static IContainer FaixaSecao(IContainer container, string fundo, string cor) => container.Background(fundo)
            .BorderLeft(3).BorderColor(cor).PaddingHorizontal(8).PaddingVertical(5).DefaultTextStyle(texto => texto.FontColor(cor));

        private static string Moeda(decimal valor) => valor.ToString("C", Cultura);

        private static FormaPagto? FormaRegistrada(FormaPagto? forma) => forma is { } valor && Enum.IsDefined(valor) ? valor : null;

        private void ComposeFooter(IContainer container)
        {
            container.Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.RelativeColumn(2); // Data
                        columns.RelativeColumn(1); // Descrição
                    });

                    table.Cell().ColumnSpan(1).Border(0.5f).Text($"  {_pastorName}");
                    table.Cell().ColumnSpan(1).Border(0.5f).Text($"  Visto");
                    table.Cell().ColumnSpan(1).Border(0.5f).Text($"  Tesoureiro");
                    table.Cell().ColumnSpan(1).Border(0.5f).Text($"  Visto");
                    table.Cell().ColumnSpan(2).Border(0.5f).Text($"  Recebido em:        /        /     ");
                });
        }
    }
}
