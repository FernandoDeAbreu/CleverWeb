namespace CleverWeb.Features.Shared;

public sealed record SeletorPeriodoViewModel(FiltroPeriodo Periodo, string Rotulo, Dictionary<string, string>? Filtros = null,
    string Acao = "Index", bool PermitirPeriodoAberto = false)
{
    public Dictionary<string, string> Rota(FiltroPeriodo periodo)
    {
        var valores = periodo.ParaRota();
        if (Filtros is not null)
        {
            foreach (var filtro in Filtros)
                valores.Add(filtro.Key, filtro.Value);
        }

        return valores;
    }
}
