using CleverWeb.Features.Caixa.ViewModels;

namespace CleverWeb.Features.Dashboard.ViewModels
{
    public class DashboardViewModel
    {
        public decimal SaldoCaixaDizimo { get; set; }
        public decimal SaldoCaixaOfertas { get; set; }
        // Regra provisória de exibição no painel.
        public decimal SaldoCaixaMissao => 0m;
        public decimal SaldoCaixaTotal => SaldoCaixaDizimo + SaldoCaixaOfertas;
        public decimal EntradasUltimosSeteDias { get; set; }
        public decimal SaidasUltimosSeteDias { get; set; }
        public IReadOnlyList<string> Periodos { get; set; } = Array.Empty<string>();
        public IReadOnlyList<decimal> EntradasPorPeriodo { get; set; } = Array.Empty<decimal>();
        public IReadOnlyList<decimal> SaidasPorPeriodo { get; set; } = Array.Empty<decimal>();
        public IEnumerable<MovimentoCaixaViewModel> Lista { get; set; } = Enumerable.Empty<MovimentoCaixaViewModel>();
    }
}
