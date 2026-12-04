using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Features.Shared;

public sealed record FiltroPeriodoPorTipoViewModel(FiltroPeriodo Periodo, string Rotulo, string Acao, TipoContribuicao? Tipo,
    string CampoTipo = "Filtro.TipoContribuicao", bool PermitirTodosOsTipos = true, string RotuloTipo = "Tipo de caixa",
    Dictionary<string, string>? FiltrosAdicionais = null)
{
    public Dictionary<string, string> Rota(TipoContribuicao? tipo, bool incluirPeriodo = true)
    {
        var rota = incluirPeriodo ? Periodo.ParaRota() : new Dictionary<string, string>();
        if (tipo is { } selecionado)
            rota[CampoTipo] = selecionado.ToString();
        if (FiltrosAdicionais is not null)
        {
            foreach (var (chave, valor) in FiltrosAdicionais)
                rota.Add(chave, valor);
        }

        return rota;
    }
}
