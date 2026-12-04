namespace CleverWeb.Features.Shared;

public sealed class ConsultaPeriodo
{
    public IntervaloPeriodo? Periodo { get; set; }
    public string? Mes { get; set; }
    public DateOnly? Data { get; set; }
    public DateOnly? Inicio { get; set; }
    public DateOnly? Fim { get; set; }

    public (FiltroPeriodo? Filtro, string? Erro) Resolver(DateTime? dataInicio, DateTime? dataFim)
    {
        if (Periodo.HasValue || Mes != null || Data.HasValue || Inicio.HasValue || Fim.HasValue)
        {
            var intervalo = Periodo ?? (Inicio.HasValue || Fim.HasValue ? IntervaloPeriodo.Personalizado : IntervaloPeriodo.Mensal);
            return FiltroPeriodo.DaConsulta(intervalo, DateOnly.FromDateTime(DateTime.Today), Mes, Data, Inicio, Fim,
                permitirPeriodoAberto: true);
        }

        if (dataInicio?.Date > dataFim?.Date)
            return (null, "Informe as datas de início e fim em ordem cronológica.");

        return (FiltroPeriodo.DeDatas(dataInicio, dataFim), null);
    }
}
