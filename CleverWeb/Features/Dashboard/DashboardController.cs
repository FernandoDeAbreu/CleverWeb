using AutoMapper;
using CleverWeb.Data;
using CleverWeb.Features.Caixa.Services;
using CleverWeb.Features.Contribuicao.ViewModels;
using CleverWeb.Features.Dashboard.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Text.Json;
using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Features.Home
{
    [Authorize]
    public class DashboardController : Controller
    {
        private readonly CleverDbContext _db;
        private readonly CaixaService _caixaService;
        private readonly IMapper _mapper;

        public DashboardController(CleverDbContext db, IMapper mapper, CaixaService caixaService)
        {
            _db = db;
            _mapper = mapper;
            _caixaService = caixaService;
        }

        public async Task<IActionResult> Index()
        {
            var tenantId = User.FindFirst("tenant_id")?.Value;
            var tenantFilter = string.IsNullOrWhiteSpace(tenantId) ? 0 : int.Parse(tenantId);

            var filto = new FiltroMovimentoCaixaViewModel {
                DataInicio = DateTime.Now.AddDays(-7),
                DataFim = DateTime.Now.AddDays(1),
            };

            var ultimasAtividades = _caixaService.ObterRelatorio(filto);

            var hoje = DateTime.Today;
            var inicioSeteDias = hoje.AddDays(-6);
            var periodos = Enumerable.Range(0, 7)
                .Select(indice => inicioSeteDias.AddDays(indice))
                .ToList();

            var contribuicoesSeteDias = await _db.Contribuicao
                .Where(c => c.TenantId == tenantFilter && c.MotivoExclusao == null && c.DataPagamento >= inicioSeteDias)
                .Select(c => new { c.DataPagamento, c.Valor })
                .ToListAsync();
            var fimSeteDias = hoje.AddDays(1);
            var despesasSeteDias = await _db.DespesasPagas
                .Where(d => d.TenantId == tenantFilter && d.DataPagamento >= inicioSeteDias && d.DataPagamento < fimSeteDias)
                .Select(d => new { DataPagamento = d.DataPagamento!.Value, d.Valor })
                .ToListAsync();

            var entradasPorPeriodo = periodos.Select(periodo => contribuicoesSeteDias
                .Where(item => item.DataPagamento.Date == periodo.Date)
                .Sum(item => item.Valor)).ToList();
            var saidasPorPeriodo = periodos.Select(periodo => despesasSeteDias
                .Where(item => item.DataPagamento.Date == periodo.Date)
                .Sum(item => item.Valor)).ToList();

            var dashboard = new DashboardViewModel
            {
                SaldoCaixaDizimo = await _caixaService.ObterSaldoAtualAsync(TipoContribuicao.Dízimo),
                SaldoCaixaOfertas = await _caixaService.ObterSaldoAtualAsync(TipoContribuicao.Oferta),
                SaldoCaixaMissao = await _caixaService.ObterSaldoAtualAsync(TipoContribuicao.Missão),
                EntradasUltimosSeteDias = contribuicoesSeteDias.Sum(item => item.Valor),
                SaidasUltimosSeteDias = despesasSeteDias.Sum(item => item.Valor),
                Periodos = periodos.Select(periodo => periodo.ToString("dd/MM", CultureInfo.InvariantCulture)).ToList(),
                EntradasPorPeriodo = entradasPorPeriodo,
                SaidasPorPeriodo = saidasPorPeriodo,
                Lista = ultimasAtividades.Lista.Take(10)
            };

            return View(dashboard);
        }
    }
}
