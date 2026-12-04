using CleverWeb.Data.Shared;
using CleverWeb.Features.Caixa.Services;
using CleverWeb.Features.Contribuicao.ViewModels;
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

        public async Task<IActionResult> Index(DateTime? dataInicio, DateTime? dataFim, Enums.TipoContribuicao? tipoContribuicao)
        {
            var vm = await _caixaService.HistoricoCaixa(dataInicio, dataFim, tipoContribuicao);
            return View(vm);
        }
        public IActionResult Fechamento(FiltroMovimentoCaixaViewModel filtro)
        {
            if (!filtro.TipoContribuicao.HasValue)
            {
                filtro = new FiltroMovimentoCaixaViewModel
                {
                    TipoContribuicao = Enum
               .GetValues(typeof(Enums.TipoContribuicao))
               .Cast<Enums.TipoContribuicao>()
               .First()
                };
            }

            var vm =  _caixaService.ObterRelatorio(filtro);
            return View(vm);
        }

        public IActionResult Movimento(int Id,
            [FromQuery(Name = "Filtro.DataInicio")] DateTime? dataInicio,
            [FromQuery(Name = "Filtro.DataFim")] DateTime? dataFim,
            [FromQuery(Name = "Filtro.TipoContribuicao")] Enums.TipoContribuicao? tipoContribuicao)
        {
            var filtro = new FiltroMovimentoCaixaViewModel
            {
                CaixaId = Id,
                DataFim = dataFim,
                DataInicio = dataInicio,
                TipoContribuicao = tipoContribuicao,
            }            ;

            var vm =  _caixaService.ObterRelatorio(filtro);
            return View(vm);
        }

        public IActionResult ExportarPdf(int Id)
        {
            var vm = _caixaService.ObterDados(Id);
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
                return RedirectToAction(nameof(Fechamento), new { filtro.TipoContribuicao, filtro.DataInicio, filtro.DataFim });
            }
        }
    }
}
