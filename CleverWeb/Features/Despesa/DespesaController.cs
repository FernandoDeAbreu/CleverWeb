using AutoMapper;
using CleverWeb.Data;
using CleverWeb.Features.Despesa.Services;
using CleverWeb.Features.Despesa.ViewModels;
using CleverWeb.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CleverWeb.Features.Despesa;

[Authorize]
public class DespesaController(
    DespesaService despesaService,
    RecorrenciaDespesaService recorrencias,
    CleverDbContext db,
    IMapper mapper) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? status, int pagina = 1, string? mes = null,
        IntervaloPeriodo periodo = IntervaloPeriodo.Mensal, DateOnly? data = null, DateOnly? inicio = null, DateOnly? fim = null)
    {
        if (!ModelState.IsValid)
            return BadRequest("Informe um período de vencimento válido.");

        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var (filtro, erro) = FiltroPeriodo.DaConsulta(periodo, hoje, mes, data, inicio, fim);
        if (filtro == null)
            return BadRequest(erro);

        var cancellationToken = HttpContext.RequestAborted;
        await recorrencias.GerarVencidasAsync(hoje.ToDateTime(TimeOnly.MinValue), cancellationToken);

        var inicioPeriodo = filtro.InicioInclusivo.GetValueOrDefault();
        var consulta = db.Despesa.AsNoTracking()
            .Where(d => d.MotivoExclusao == null && d.DataVencimento >= inicioPeriodo);
        status = status is "pendentes" or "pagas" ? status : null;
        consulta = status switch
        {
            "pendentes" => consulta.Where(d => d.DataPagamento == null),
            "pagas" => consulta.Where(d => d.DataPagamento != null),
            _ => consulta
        };

        if (filtro.FimExclusivo is { } fimExclusivo)
            consulta = consulta.Where(d => d.DataVencimento < fimExclusivo);

        const int registrosPorPagina = 20;
        var linhas = await consulta.Select(d => new LinhaDespesa(d.Id, d.Valor, d.DataVencimento, d.DataPagamento, null))
            .ToListAsync(cancellationToken);
        if (status != "pagas" && filtro.Fim is { } fimPrevisao && fimPrevisao > hoje)
        {
            var inicioPrevisao = filtro.Inicio is { } inicioSelecionado && inicioSelecionado > hoje ? inicioSelecionado : hoje.AddDays(1);
            var previsoes = await recorrencias.PreverAsync(inicioPrevisao, fimPrevisao, cancellationToken);
            linhas.AddRange(previsoes.Select(p => new LinhaDespesa(0, p.Valor, p.DataVencimento, null, p)));
        }

        var totalRegistros = linhas.Count;
        var totalPaginas = Math.Max(1, (totalRegistros + registrosPorPagina - 1) / registrosPorPagina);
        pagina = Math.Clamp(pagina, 1, totalPaginas);
        var linhasDaPagina = linhas.OrderBy(l => l.Pagamento.HasValue)
            .ThenBy(l => l.Pagamento == null ? l.Vencimento : null)
            .ThenByDescending(l => l.Pagamento)
            .ThenByDescending(l => l.Id)
            .ThenBy(l => l.Previsao?.RecorrenciaId)
            .Skip((pagina - 1) * registrosPorPagina)
            .Take(registrosPorPagina)
            .ToList();
        var ids = linhasDaPagina.Where(l => l.Previsao == null).Select(l => l.Id).ToArray();
        var despesas = await consulta.Where(d => ids.Contains(d.Id)).Include(d => d.Fornecedor)
            .ToDictionaryAsync(d => d.Id, cancellationToken);
        var itens = linhasDaPagina.Select(l => l.Previsao ?? mapper.Map<DespesaViewModel?>(despesas.GetValueOrDefault(l.Id)))
            .OfType<DespesaViewModel>().ToList();

        return View(new ListaDespesasViewModel(
            itens, status, filtro, pagina, totalPaginas, totalRegistros, linhas.Sum(l => l.Valor)));
    }

    private sealed record LinhaDespesa(int Id, decimal Valor, DateTime? Vencimento, DateTime? Pagamento, DespesaViewModel? Previsao);

    [HttpGet]
    public async Task<IActionResult> Create() => View(await despesaService.Create());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DespesaViewModel model)
    {
        model.Id = 0;
        if (ModelState.IsValid)
        {
            try
            {
                if (await despesaService.Create(model))
                {
                    TempData["Success"] = "Despesa registrada.";
                    return RedirectToAction(nameof(Index));
                }
                ModelState.AddModelError(nameof(model.FornecedorId), "Selecione um fornecedor da igreja atual.");
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        model.FornecedorList = await despesaService.FornecedoresAsync();
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var model = await BuscarAsync(id);
        return model == null ? NotFound() : View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var model = await BuscarAsync(id);
        if (model == null)
            return NotFound();
        if (!model.PodeEditar)
            return VoltarComErro(id, "Esta despesa não pode ser editada.");

        model.DataPagamento ??= DateTime.Today;
        model.FornecedorList = await despesaService.FornecedoresAsync();
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, DespesaViewModel model)
    {
        if (id != model.Id)
            return BadRequest();

        var atual = await BuscarAsync(id);
        if (atual == null)
            return NotFound();
        if (!atual.PodeEditar)
            return VoltarComErro(id, "Esta despesa não pode ser editada.");

        if (ModelState.IsValid)
        {
            try
            {
                if (await despesaService.EditarAsync(id, model))
                {
                    TempData["Success"] = "Despesa atualizada.";
                    return RedirectToAction(nameof(Details), new { id });
                }
                ModelState.AddModelError(nameof(model.FornecedorId), "Selecione um fornecedor da igreja atual.");
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        model.FornecedorList = await despesaService.FornecedoresAsync();
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AtualizarPagamento(int id, bool paga, DateTime? dataPagamento)
    {
        if (!ModelState.IsValid)
            return VoltarComErro(id, "Informe uma data de pagamento válida.");

        try
        {
            await despesaService.AtualizarPagamentoAsync(id, paga, dataPagamento);
            TempData["Success"] = paga ? "Pagamento registrado." : "Pagamento desfeito.";
        }
        catch (InvalidOperationException ex)
        {
            return VoltarComErro(id, ex.Message);
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Estornar(int id)
    {
        var model = await BuscarAsync(id);
        if (model == null)
            return NotFound();
        return model.PodeEditar ? View(model) : VoltarComErro(id, "Esta despesa não pode ser estornada.");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Estornar(int id, string? motivoExclusao)
    {
        var model = await BuscarAsync(id);
        if (model == null)
            return NotFound();
        if (!model.PodeEditar)
            return VoltarComErro(id, "Esta despesa não pode ser estornada.");

        try
        {
            await despesaService.Estornar(id, motivoExclusao);
            TempData["Success"] = "Despesa estornada.";
            return RedirectToAction(nameof(Index));
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(nameof(model.MotivoExclusao), ex.Message);
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Recorrencias()
    {
        await recorrencias.GerarVencidasAsync(DateTime.Today, HttpContext.RequestAborted);
        var despesasFixas = await db.RecorrenciaDespesa.AsNoTracking().Include(r => r.Fornecedor)
            .OrderByDescending(r => r.ProximoVencimento.HasValue).ThenBy(r => r.Descricao).ToListAsync();
        return View(despesasFixas);
    }

    [HttpGet]
    public async Task<IActionResult> EditarRecorrencia(int id)
    {
        var model = await BuscarRecorrenciaAsync(id);
        if (model == null)
            return NotFound();
        if (!model.ProximoVencimento.HasValue)
            return RedirectToAction(nameof(Recorrencias));

        model.FornecedorList = await despesaService.FornecedoresAsync();
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditarRecorrencia(int id, RecorrenciaDespesaViewModel model)
    {
        if (id != model.Id)
            return BadRequest();

        var atual = await BuscarRecorrenciaAsync(id);
        if (atual == null)
            return NotFound();
        if (!atual.ProximoVencimento.HasValue)
            return RedirectToAction(nameof(Recorrencias));

        if (ModelState.IsValid)
        {
            try
            {
                await recorrencias.AtualizarAsync(model);
                TempData["Success"] = "Recorrência atualizada para as próximas despesas.";
                return RedirectToAction(nameof(Recorrencias));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        model.ProximoVencimento = atual.ProximoVencimento;
        model.FornecedorList = await despesaService.FornecedoresAsync();
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EncerrarRecorrencia(int id)
    {
        try
        {
            await recorrencias.EncerrarAsync(id);
            TempData["Success"] = "Recorrência encerrada.";
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Recorrencias));
    }

    private async Task<DespesaViewModel?> BuscarAsync(int id)
    {
        var despesa = await db.Despesa.AsNoTracking().Include(d => d.Fornecedor).SingleOrDefaultAsync(d => d.Id == id);
        return mapper.Map<DespesaViewModel?>(despesa);
    }

    private Task<RecorrenciaDespesaViewModel?> BuscarRecorrenciaAsync(int id) => db.RecorrenciaDespesa.AsNoTracking()
        .Where(r => r.Id == id)
        .Select(r => new RecorrenciaDespesaViewModel
        {
            Id = r.Id,
            Descricao = r.Descricao,
            Valor = r.Valor,
            CaixaSaida = r.CaixaSaida,
            FornecedorId = r.FornecedorId,
            DiaVencimento = r.DiaVencimento,
            ProximoVencimento = r.ProximoVencimento
        })
        .SingleOrDefaultAsync();

    private IActionResult VoltarComErro(int id, string mensagem)
    {
        TempData["Error"] = mensagem;
        return RedirectToAction(nameof(Details), new { id });
    }
}
