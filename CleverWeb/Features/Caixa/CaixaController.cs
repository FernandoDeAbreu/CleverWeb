using CleverWeb.Data.Shared;
using CleverWeb.Features.Caixa.Services;
using CleverWeb.Features.Caixa.ViewModels;
using CleverWeb.Features.Contribuicao.ViewModels;
using CleverWeb.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CleverWeb.Features.Caixa
{
    [Authorize]
    public class CaixaController : Controller
    {
        private readonly CaixaService _caixaService;

        public CaixaController(CaixaService caixaService)
        {
            _caixaService = caixaService;
        }

        [HttpGet]
        public async Task<IActionResult> Index(DateTime? dataInicio, DateTime? dataFim, Enums.TipoContribuicao? tipoContribuicao,
            [FromQuery] ConsultaPeriodo consulta)
        {
            if (!ModelState.IsValid)
                return BadRequest("Informe um período e um tipo de caixa válidos.");

            var (periodo, erro) = consulta.Resolver(dataInicio, dataFim);
            if (periodo == null)
                return BadRequest(erro);

            var caixas = await _caixaService.HistoricoCaixa(periodo.InicioInclusivo, periodo.DataFinal, tipoContribuicao);
            return View(new HistoricoCaixaViewModel(caixas, periodo, tipoContribuicao));
        }

        [HttpGet]
        public IActionResult Fechamento(FiltroMovimentoCaixaViewModel filtro, [FromQuery] ConsultaPeriodo consulta)
        {
            if (!ModelState.IsValid)
                return BadRequest("Informe um período e um tipo de caixa válidos.");

            var (periodo, erro) = consulta.Resolver(filtro.DataInicio, filtro.DataFim);
            if (periodo == null)
                return BadRequest(erro);

            filtro.CaixaId = 0;
            filtro.TipoContribuicao ??= Enum.GetValues<Enums.TipoContribuicao>()[0];
            filtro.DataInicio = periodo.InicioInclusivo;
            filtro.DataFim = periodo.DataFinal;
            var vm = _caixaService.ObterRelatorio(filtro);
            vm.Periodo = periodo;
            return View(vm);
        }

        [HttpGet]
        public IActionResult Movimento(int id)
        {
            var vm = _caixaService.ObterDados(id);
            return vm == null ? NotFound() : View(vm);
        }

        public IActionResult ExportarPdf(int id)
        {
            var vm = _caixaService.ObterDados(id);
            if (vm == null)
                return NotFound();

            var pdf = _caixaService.ExportarPdf(vm);
            return File(pdf, "application/pdf", "Contribuicoes.pdf");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelarFechamento(int id, string? motivoCancelamento)
        {
            try
            {
                var usuarioId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var idUsuario)
                    ? idUsuario
                    : (int?)null;

                await _caixaService.CancelarFechamento(id, motivoCancelamento, usuarioId);
                TempData["MensagemSucesso"] = "Fechamento cancelado com sucesso.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["MensagemErro"] = ex.Message;
            }

            return RedirectToAction(nameof(Movimento), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> FecharCaixa(FiltroMovimentoCaixaViewModel filtro)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId) || usuarioId <= 0)
                return Forbid();

            if (!ModelState.IsValid)
                return BadRequest();

            try
            {
                await _caixaService.FecharCaixa(filtro, usuarioId);
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                TempData["MensagemErro"] = ex.Message;
                var rota = filtro.DataInicio > filtro.DataFim ? new Dictionary<string, string>()
                    : FiltroPeriodo.DeDatas(filtro.DataInicio, filtro.DataFim).ParaRota();
                if (filtro.TipoContribuicao is { } tipo && Enum.IsDefined(tipo))
                    rota["Filtro.TipoContribuicao"] = tipo.ToString();
                return RedirectToAction(nameof(Fechamento), rota);
            }
        }
    }
}
