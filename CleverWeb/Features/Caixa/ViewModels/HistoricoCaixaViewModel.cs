using CleverWeb.Features.Shared;
using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Features.Caixa.ViewModels;

public sealed record HistoricoCaixaViewModel(IReadOnlyList<CaixaViewModel> Itens, FiltroPeriodo Periodo, TipoContribuicao? Tipo);
