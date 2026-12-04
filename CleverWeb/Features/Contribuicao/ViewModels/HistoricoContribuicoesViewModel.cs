using CleverWeb.Features.Shared;

namespace CleverWeb.Features.Contribuicao.ViewModels;

public sealed record HistoricoContribuicoesViewModel(
    IReadOnlyList<ContribuicaoViewModel> Itens,
    FiltroPeriodo Periodo,
    int Pagina,
    int TotalPaginas,
    int TotalRegistros);
