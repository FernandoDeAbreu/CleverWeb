using CleverWeb.Features.Shared;

namespace CleverWeb.Features.Despesa.ViewModels;

public record ListaDespesasViewModel(
    IReadOnlyList<DespesaViewModel> Itens,
    string? Status,
    FiltroPeriodo Periodo,
    int Pagina,
    int TotalPaginas,
    int TotalRegistros,
    decimal ValorTotal);
