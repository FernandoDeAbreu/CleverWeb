using AutoMapper;
using CleverWeb.Data;
using CleverWeb.Features.Contribuicao.Services;
using CleverWeb.Features.Contribuicao.ViewModels;
using CleverWeb.Features.Membro.ViewModels;
using CleverWeb.Features.Shared;
using CleverWeb.Infrastructure.Tenant;
using CleverWeb.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Features.Contribuicao
{
    [Authorize]
    public class ContribuicaoController : Controller
    {
        private readonly CleverDbContext _db;
        private readonly ContribuicaoService _contribuicaoService;
        private readonly IMapper _mapper;
        private readonly ITenantAccessor _tenantAccessor;

        public ContribuicaoController(ContribuicaoService contribuicaoService, CleverDbContext db, IMapper mapper, ITenantAccessor tenantAccessor)
        {
            _contribuicaoService = contribuicaoService;
            _db = db;
            _mapper = mapper;
            _tenantAccessor = tenantAccessor;
        }
   
        [HttpGet]
        public async Task<IActionResult> Index(int pagina = 1, string? mes = null, IntervaloPeriodo periodo = IntervaloPeriodo.Mensal,
            DateOnly? data = null, DateOnly? inicio = null, DateOnly? fim = null, CancellationToken cancellationToken = default)
        {
            if (!ModelState.IsValid)
                return BadRequest("Informe um período de pagamento válido.");

            var hoje = DateOnly.FromDateTime(DateTime.Today);
            var (filtro, erro) = FiltroPeriodo.DaConsulta(periodo, hoje, mes, data, inicio, fim);
            if (filtro == null)
                return BadRequest(erro);

            var tenantId = _tenantAccessor.CurrentTenantId ?? 0;
            var inicioInclusivo = filtro.InicioInclusivo.GetValueOrDefault();
            var consulta = _db.Contribuicao.AsNoTracking()
                .Where(c => c.MotivoExclusao == null && c.TenantId == tenantId && c.DataPagamento >= inicioInclusivo);
            if (filtro.FimExclusivo is { } fimExclusivo)
                consulta = consulta.Where(c => c.DataPagamento < fimExclusivo);

            const int registrosPorPagina = 20;
            var totalRegistros = await consulta.CountAsync(cancellationToken);
            var totalPaginas = Math.Max(1, (totalRegistros + registrosPorPagina - 1) / registrosPorPagina);
            pagina = Math.Clamp(pagina, 1, totalPaginas);
            var contribuicoes = await consulta.Include(c => c.Membro)
                .OrderByDescending(c => c.DataLancamanto).ThenByDescending(c => c.Id)
                .Skip((pagina - 1) * registrosPorPagina).Take(registrosPorPagina)
                .ToListAsync(cancellationToken);

            return View(new HistoricoContribuicoesViewModel(
                _mapper.Map<List<ContribuicaoViewModel>>(contribuicoes), filtro, pagina, totalPaginas, totalRegistros));
        }

        [HttpGet]
        public async Task<IActionResult> MembroList(string? nome, CancellationToken cancellationToken = default)
        {
            var tenantId = _tenantAccessor.CurrentTenantId ?? 0;

            var membros = await _db.Membro.AsNoTracking()
                .Where(m => m.TenantId == tenantId)
                .OrderBy(m => m.Nome)
                .ToListAsync(cancellationToken);

            ViewBag.NomePesquisa = nome?.Trim();
            return View(_mapper.Map<List<MembroViewModel>>(membros));
        }

        public IActionResult Create(int id)
        {
            var membro = _db.Membro.AsNoTracking().FirstOrDefault(m => m.Id == id);
            if (membro == null)
                return NotFound();

            ViewBag.Membro = membro.Nome;
            ViewBag.MembroId = id;
            return View(new ContribuicaoViewModel { SolicitacaoId = Guid.NewGuid() });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(int membroId, ContribuicaoViewModel model)
        {
            if (!ModelState.IsValid)
            {
                var membro = await _db.Membro.AsNoTracking().FirstOrDefaultAsync(m => m.Id == membroId);
                if (membro == null)
                    return NotFound();
                ViewBag.Membro = membro.Nome;
                ViewBag.MembroId = membro.Id;
                return View(model);
            }

            var id = await _contribuicaoService.Criar(membroId, model);
            return id.HasValue ? RedirectToAction(nameof(Comprovante), new { id }) : NotFound();
        }

        public IActionResult Details(int id)
        {
            var tenantId = _tenantAccessor.CurrentTenantId ?? 0;
            var contribuicao = _db.Contribuicao.Include(c => c.Membro).FirstOrDefault(m => m.Id == id && m.TenantId == tenantId);
            if (contribuicao == null)
                return NotFound();

            ViewBag.MembroId = contribuicao.MembroId;
            ViewBag.Membro = contribuicao.Membro?.Nome;
            var vm = _mapper.Map<ContribuicaoViewModel>(contribuicao);
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Estornar(int id, string? motivoExclusao)
        {
            if (string.IsNullOrWhiteSpace(motivoExclusao) || motivoExclusao.Trim().Length < 15)
            {
                TempData["Error"] = "O motivo do estorno deve ser informado e conter no mínimo 15 caracteres.";
                return RedirectToAction(nameof(Details), new { id });
            }

            try
            {
                await _contribuicaoService.Estornar(id, motivoExclusao);
                TempData["Success"] = "Contribuição estornada com sucesso.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Error"] = ex.Message;
                return RedirectToAction(nameof(Details), new { id });
            }

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Comprovante(int id)
        {
            var contribuicao = await _contribuicaoService.ObterComprovante(id);

            if (contribuicao == null)
                return NotFound();

            return View(contribuicao);
        }

        public async Task<IActionResult> ImprimirComprovante(int id, bool termico = false)
        {
            var document = await _contribuicaoService.ImprimirComprovante(id, termico);
            if (document == null)
                return NotFound();

            if (!termico)
                return File(document, "application/pdf", $"Recibo-{id}.pdf");

            Response.Headers.ContentDisposition = $"inline; filename=\"Recibo-{id}-80mm.pdf\"";
            return File(document, "application/pdf");
        }

        [HttpGet]
        public IActionResult Relatorio(FiltroContribuicaoViewModel filtro, [FromQuery] ConsultaPeriodo consulta)
        {
            var (relatorio, erro) = PrepararRelatorio(filtro, consulta);
            return relatorio == null ? BadRequest(erro) : View(relatorio);
        }

        [HttpGet]
        public IActionResult ExportarPdf(FiltroContribuicaoViewModel filtro, [FromQuery] ConsultaPeriodo consulta)
        {
            var (relatorio, erro) = PrepararRelatorio(filtro, consulta);
            if (relatorio == null)
                return BadRequest(erro);

            var pdf = _contribuicaoService.ExportarPdf(relatorio);
            return File(pdf, "application/pdf", "Contribuicoes.pdf");
        }

        private (RelatorioContribuicaoViewModel? Relatorio, string? Erro) PrepararRelatorio(
            FiltroContribuicaoViewModel filtro, ConsultaPeriodo consulta)
        {
            if (!ModelState.IsValid)
                return (null, "Informe um período e um tipo de contribuição válidos.");

            var (periodo, erro) = consulta.Resolver(filtro.DataInicio, filtro.DataFim);
            if (periodo == null)
                return (null, erro);

            filtro.DataInicio = periodo.InicioInclusivo;
            filtro.DataFim = periodo.DataFinal;
            var relatorio = _contribuicaoService.ObterRelatorio(filtro);
            relatorio.Periodo = periodo;
            return (relatorio, null);
        }
    }
}
