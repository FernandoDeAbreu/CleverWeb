using CleverWeb.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Globalization;

namespace CleverWeb.Data.Reports
{
    public class ReciboContribuicaoReport : IDocument
    {
        private const string CorPrincipal = "#17233B";
        private const string CorSecundaria = "#53627B";
        private const string CorBorda = "#DCE4EF";
        private const string Igreja = "Igreja Evangélica Assembleia de Deus";
        private const string Filiacao = "COMADESMA FILIADA À CGADB";
        private const string Titulo = "Recibo de contribuição voluntária";
        private const string Mensagem = "Viva sob as promessas de Malaquias 3:10";
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");

        private readonly Contribuicao _contribuicao;
        private readonly string _tenantName;
        private readonly string _tenantAddress;
        private readonly string _pastorName;
        private readonly bool _termico;

        public ReciboContribuicaoReport(Contribuicao contribuicao, string tenantName, string tenantAddress, string pastorName, bool termico = false)
        {
            _contribuicao = contribuicao;
            _tenantName = tenantName;
            _tenantAddress = tenantAddress;
            _pastorName = pastorName;
            _termico = termico;
        }

        private string Membro => _contribuicao.Membro?.Nome ?? "Membro indisponível";
        private string FormaPagamento => Enum.IsDefined(_contribuicao.FormaPagto) ? _contribuicao.FormaPagto.ToString() : "Não informada";
        private string Valor => _contribuicao.Valor.ToString("C", Cultura);
        private string DataPagamento => _contribuicao.DataPagamento.ToString("dd/MM/yyyy", Cultura);

        public DocumentMetadata GetMetadata() => DocumentMetadata.Default;

        public void Compose(IDocumentContainer container)
        {
            container.Page(page =>
            {
                if (_termico)
                {
                    page.ContinuousSize(80, Unit.Millimetre);
                    page.MarginHorizontal(6, Unit.Millimetre);
                    page.MarginVertical(4, Unit.Millimetre);
                    page.DefaultTextStyle(x => x.FontSize(9).FontColor(Colors.Black));
                    page.Content().Element(ComposeTermico);
                    return;
                }

                page.Size(PageSizes.A4);
                page.Margin(36);
                page.DefaultTextStyle(x => x.FontSize(11).FontColor(CorPrincipal));

                page.Header().Element(ComposeHeader);
                page.Content().Element(ComposeContent);
            });
        }

        private void ComposeHeader(IContainer container)
        {
            container.BorderBottom(0.75f).BorderColor(CorBorda).PaddingBottom(12).Column(coluna =>
            {
                coluna.Item().Row(linha =>
                {
                    linha.ConstantItem(57).Height(62).Image(LogosInstitucionais.Comadesma).FitArea();
                    linha.RelativeItem().PaddingHorizontal(12).AlignMiddle().Column(identidade =>
                    {
                        identidade.Spacing(5);
                        identidade.Item().AlignCenter().Text($"{Igreja} - SETA").FontSize(15).Bold();
                        identidade.Item().AlignCenter().Text(Filiacao).FontSize(10).SemiBold().FontColor(CorSecundaria);
                    });
                    linha.ConstantItem(57).Height(62).Image(LogosInstitucionais.Cgadb).FitArea();
                });

                coluna.Item().PaddingTop(9).AlignCenter().Text($"Congregação: {_tenantName}").SemiBold();
                if (!string.IsNullOrWhiteSpace(_tenantAddress))
                    coluna.Item().PaddingTop(2).AlignCenter().Text(_tenantAddress).FontSize(10).FontColor(CorSecundaria);
            });
        }

        private void ComposeContent(IContainer container)
        {
            container.PaddingTop(19).Column(coluna =>
            {
                coluna.Spacing(12);
                coluna.Item().Row(linha =>
                {
                    linha.RelativeItem().Text(Titulo).FontSize(19).Bold();
                    linha.ConstantItem(90).AlignMiddle().AlignRight().Text($"Nº {_contribuicao.Id}").FontColor(CorSecundaria);
                });

                coluna.Item().Border(0.75f).BorderColor(CorBorda).Padding(13).Column(dados =>
                {
                    dados.Spacing(10);
                    dados.Item().Row(linha =>
                    {
                        linha.Spacing(12);
                        linha.RelativeItem().AlignMiddle().Element(campo => Campo(campo, "Membro", Membro));
                        linha.ConstantItem(152).Background("#EDF2FF").Padding(9).Column(valor =>
                        {
                            valor.Item().AlignRight().Text("Valor da contribuição").FontSize(9).FontColor(CorSecundaria);
                            valor.Item().AlignRight().Text(Valor).FontSize(19).Bold();
                        });
                    });

                    dados.Item().LineHorizontal(0.75f).LineColor(CorBorda);
                    dados.Item().Row(linha =>
                    {
                        linha.Spacing(12);
                        linha.RelativeItem().Element(campo => Campo(campo, "Tipo de contribuição", _contribuicao.TipoContribuicao.ToString()));
                        linha.RelativeItem().Element(campo => Campo(campo, "Forma de pagamento", FormaPagamento));
                        linha.RelativeItem().Element(campo => Campo(campo, "Data do pagamento", DataPagamento));
                    });
                });

                coluna.Item().AlignCenter().Text(Mensagem).FontSize(10).Italic().FontColor(CorSecundaria);
                coluna.Item().PaddingTop(22).AlignCenter().Width(245).BorderTop(0.75f).BorderColor(CorBorda).PaddingTop(5).Column(assinatura =>
                {
                    if (!string.IsNullOrWhiteSpace(_pastorName))
                        assinatura.Item().AlignCenter().Text(_pastorName).SemiBold();

                    assinatura.Item().AlignCenter().Text("Pastor congregacional").FontSize(9).FontColor(CorSecundaria);
                });
            });
        }

        private void ComposeTermico(IContainer container)
        {
            container.Column(coluna =>
            {
                coluna.Spacing(7);
                coluna.Item().AlignCenter().Width(110).Row(linha =>
                {
                    linha.Spacing(14);
                    linha.RelativeItem().Height(45).AlignCenter().AlignMiddle().Image(LogosInstitucionais.Comadesma).FitArea();
                    linha.RelativeItem().Height(45).AlignCenter().AlignMiddle().Image(LogosInstitucionais.Cgadb).FitArea();
                });
                coluna.Item().Column(identidade =>
                {
                    identidade.Spacing(3);
                    identidade.Item().Text(Igreja).FontSize(11).Bold().AlignCenter();
                    identidade.Item().Text($"SETA · {Filiacao}").FontSize(8.5f).AlignCenter();
                    identidade.Item().Text($"Congregação: {_tenantName}").SemiBold().AlignCenter();
                    if (!string.IsNullOrWhiteSpace(_tenantAddress))
                        identidade.Item().Text(_tenantAddress).AlignCenter();
                });

                coluna.Item().LineHorizontal(0.65f);
                coluna.Item().Column(titulo =>
                {
                    titulo.Item().Text(Titulo).FontSize(12).Bold().AlignCenter();
                    titulo.Item().Text($"Nº {_contribuicao.Id}").AlignCenter();
                });
                coluna.Item().Column(dados =>
                {
                    dados.Spacing(4);
                    dados.Item().Element(campo => CampoTermico(campo, "Membro", Membro));
                    dados.Item().Element(campo => CampoTermico(campo, "Tipo de contribuição", _contribuicao.TipoContribuicao.ToString()));
                    dados.Item().Element(campo => CampoTermico(campo, "Forma de pagamento", FormaPagamento));
                    dados.Item().Element(campo => CampoTermico(campo, "Data do pagamento", DataPagamento));
                });

                coluna.Item().LineHorizontal(0.65f);
                coluna.Item().Column(valor =>
                {
                    valor.Item().Text("Valor da contribuição").AlignCenter();
                    valor.Item().Text(Valor).FontSize(17).Bold().AlignCenter();
                });
                coluna.Item().Text(Mensagem).FontSize(8.5f).AlignCenter();
                coluna.Item().PaddingTop(12).AlignCenter().Width(150).BorderTop(0.65f).PaddingTop(4).Column(assinatura =>
                {
                    if (!string.IsNullOrWhiteSpace(_pastorName))
                        assinatura.Item().Text(_pastorName).SemiBold().AlignCenter();

                    assinatura.Item().Text("Pastor congregacional").FontSize(8.5f).AlignCenter();
                });
            });
        }

        private static void CampoTermico(IContainer container, string rotulo, string valor)
        {
            container.Text(texto =>
            {
                texto.Span($"{rotulo}: ").SemiBold();
                texto.Span(valor);
            });
        }

        private static void Campo(IContainer container, string rotulo, string valor)
        {
            container.Column(coluna =>
            {
                coluna.Spacing(2);
                coluna.Item().Text(rotulo).FontSize(9).FontColor(CorSecundaria);
                coluna.Item().Text(valor).FontSize(12).SemiBold();
            });
        }
    }
}
