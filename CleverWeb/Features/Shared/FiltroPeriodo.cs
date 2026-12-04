using System.Globalization;

namespace CleverWeb.Features.Shared;

public enum IntervaloPeriodo
{
    Mensal,
    Diario,
    Semanal,
    Personalizado,
    Todos
}

public sealed record FiltroPeriodo(IntervaloPeriodo Intervalo, DateOnly? Inicio, DateOnly? Fim)
{
    public static FiltroPeriodo SemFiltro { get; } = new(IntervaloPeriodo.Todos, null, null);
    public DateTime? InicioInclusivo => Inicio?.ToDateTime(TimeOnly.MinValue);
    public DateTime? DataFinal => Fim?.ToDateTime(TimeOnly.MinValue);
    public DateTime? FimExclusivo => Fim is { } fim && fim < DateOnly.MaxValue ? fim.AddDays(1).ToDateTime(TimeOnly.MinValue) : null;

    public static FiltroPeriodo DeDatas(DateTime? inicio, DateTime? fim) => Personalizado(
        inicio is { } primeiraData ? DateOnly.FromDateTime(primeiraData) : null,
        fim is { } ultimaData ? DateOnly.FromDateTime(ultimaData) : null);

    private static FiltroPeriodo Personalizado(DateOnly? inicio, DateOnly? fim) => inicio.HasValue || fim.HasValue
        ? new(IntervaloPeriodo.Personalizado, inicio, fim)
        : SemFiltro;

    public static (FiltroPeriodo? Filtro, string? Erro) DaConsulta(IntervaloPeriodo periodo, DateOnly hoje,
        string? mes, DateOnly? data, DateOnly? inicio, DateOnly? fim, bool permitirPeriodoAberto = false)
    {
        if (!Enum.IsDefined(periodo) || (periodo == IntervaloPeriodo.Todos && !permitirPeriodoAberto))
            return (null, "Informe um período válido.");

        if (periodo == IntervaloPeriodo.Todos)
            return (SemFiltro, null);

        if (periodo == IntervaloPeriodo.Personalizado)
        {
            if ((!permitirPeriodoAberto && (!inicio.HasValue || !fim.HasValue)) || inicio > fim)
                return (null, "Informe as datas de início e fim em ordem cronológica.");

            return (Personalizado(inicio, fim), null);
        }

        var referencia = data ?? hoje;
        if (periodo == IntervaloPeriodo.Mensal && !string.IsNullOrWhiteSpace(mes))
        {
            if (!DateTime.TryParseExact(mes, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var mesSelecionado))
                return (null, "Informe o mês no formato AAAA-MM.");

            referencia = DateOnly.FromDateTime(mesSelecionado);
        }

        return (Criar(periodo, referencia), null);
    }

    public static FiltroPeriodo Criar(IntervaloPeriodo intervalo, DateOnly referencia)
    {
        if (intervalo == IntervaloPeriodo.Todos)
            return SemFiltro;

        if (intervalo == IntervaloPeriodo.Mensal)
        {
            var inicio = new DateOnly(referencia.Year, referencia.Month, 1);
            var fim = new DateOnly(referencia.Year, referencia.Month, DateTime.DaysInMonth(referencia.Year, referencia.Month));
            return new(intervalo, inicio, fim);
        }

        if (intervalo == IntervaloPeriodo.Semanal)
        {
            var diasDesdeSegunda = ((int)referencia.DayOfWeek + 6) % 7;
            var inicio = referencia.AddDays(-diasDesdeSegunda);
            return new(intervalo, inicio, inicio.AddDays(Math.Min(6, DateOnly.MaxValue.DayNumber - inicio.DayNumber)));
        }

        return new(IntervaloPeriodo.Diario, referencia, referencia);
    }

    public FiltroPeriodo? Deslocar(int direcao)
    {
        if (Inicio is not { } inicio || Intervalo == IntervaloPeriodo.Personalizado)
            return null;

        if (Intervalo == IntervaloPeriodo.Mensal)
        {
            var indiceMes = (inicio.Year - 1) * 12 + inicio.Month - 1 + direcao;
            return indiceMes is >= 0 and < 9999 * 12 ? Criar(Intervalo, inicio.AddMonths(direcao)) : null;
        }

        var dia = inicio.DayNumber + direcao * (Intervalo == IntervaloPeriodo.Semanal ? 7 : 1);
        return dia >= 0 && dia <= DateOnly.MaxValue.DayNumber ? Criar(Intervalo, DateOnly.FromDayNumber(dia)) : null;
    }

    public Dictionary<string, string> ParaRota()
    {
        if (Intervalo == IntervaloPeriodo.Mensal)
            return new() { ["mes"] = Inicio.GetValueOrDefault().ToString("yyyy-MM", CultureInfo.InvariantCulture) };

        var rota = new Dictionary<string, string> { ["periodo"] = Intervalo.ToString() };
        if (Intervalo == IntervaloPeriodo.Personalizado)
        {
            if (Inicio is { } inicio) rota["inicio"] = DataNaUrl(inicio);
            if (Fim is { } fim) rota["fim"] = DataNaUrl(fim);
        }
        else if (Inicio is { } data)
        {
            rota["data"] = DataNaUrl(data);
        }

        return rota;
    }

    public static string DataNaUrl(DateOnly data) => data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
