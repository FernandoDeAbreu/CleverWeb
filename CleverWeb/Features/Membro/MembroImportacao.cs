using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CleverWeb.Features.Membro.Services;
using CleverWeb.Features.Membro.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

namespace CleverWeb.Features.Membro;

public partial class MembroController
{
    private const string SessaoImportacao = "membros-importacao";

    [HttpGet]
    public async Task<IActionResult> Importar(CancellationToken cancellationToken)
    {
        if (!_tenantAccessor.IsGlobalAdmin)
            return Forbid();

        return View(await MontarImportacaoAsync(0, cancellationToken));
    }

    [HttpGet]
    public IActionResult ModeloImportacao()
    {
        if (!_tenantAccessor.IsGlobalAdmin)
            return Forbid();

        return File(Encoding.UTF8.GetBytes("\uFEFFNome;Data de nascimento;Telefone\r\n"),
            "text/csv; charset=utf-8", "modelo-membros.csv");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(ImportacaoMembrosService.LimiteArquivo + 65536)]
    public async Task<IActionResult> Importar(int tenantId, IFormFile? arquivo,
        [FromServices] ImportacaoMembrosService importacao, CancellationToken cancellationToken)
    {
        if (!_tenantAccessor.IsGlobalAdmin || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } usuarioId)
            return Forbid();

        HttpContext.Session.Remove(SessaoImportacao);
        var model = await MontarImportacaoAsync(tenantId, cancellationToken);
        if (model.Congregacao is null)
            ModelState.AddModelError(nameof(tenantId), "Selecione uma congregação ativa.");
        if (arquivo is null || arquivo.Length == 0 || arquivo.Length > ImportacaoMembrosService.LimiteArquivo)
            ModelState.AddModelError(nameof(arquivo), "Selecione um arquivo CSV de até 1 MB.");
        if (!ModelState.IsValid)
            return View(model);

        PreviaImportacaoMembros previa;
        try
        {
            await using var conteudo = arquivo!.OpenReadStream();
            previa = await importacao.AnalisarAsync(tenantId, conteudo, cancellationToken);
        }
        catch (InvalidDataException erro)
        {
            ModelState.AddModelError(nameof(arquivo), erro.Message);
            return View(model);
        }
        catch (MalformedLineException erro)
        {
            ModelState.AddModelError(nameof(arquivo), $"CSV inválido na linha {erro.LineNumber}. Confira as aspas e os separadores.");
            return View(model);
        }
        catch (DecoderFallbackException)
        {
            ModelState.AddModelError(nameof(arquivo), "Salve o arquivo como CSV UTF-8 e envie novamente.");
            return View(model);
        }

        if (previa.Novos.Count == 0)
            return View(model with { Previa = previa });

        var lote = new LoteImportacao(Guid.NewGuid(), usuarioId, tenantId, model.Congregacao!,
            DateTimeOffset.UtcNow.AddMinutes(30), previa.Novos);
        HttpContext.Session.SetString(SessaoImportacao, JsonSerializer.Serialize(lote));
        return View(model with { Previa = previa, LoteId = lote.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmarImportacao(Guid loteId,
        [FromServices] ImportacaoMembrosService importacao, CancellationToken cancellationToken)
    {
        if (!_tenantAccessor.IsGlobalAdmin)
            return Forbid();

        var salvo = HttpContext.Session.GetString(SessaoImportacao);
        var lote = salvo is null ? null : JsonSerializer.Deserialize<LoteImportacao>(salvo);
        if (lote is null || lote.Id != loteId || lote.UsuarioId != User.FindFirstValue(ClaimTypes.NameIdentifier)
            || lote.ExpiraEm <= DateTimeOffset.UtcNow)
        {
            TempData["Error"] = "A prévia não está disponível. Envie o CSV novamente para conferir o lote.";
            return RedirectToAction(nameof(Importar));
        }

        HttpContext.Session.Remove(SessaoImportacao);
        if (!await importacao.ConfirmarAsync(lote.TenantId, lote.Novos, cancellationToken))
        {
            TempData["Error"] = "Os cadastros ou a congregação mudaram desde a prévia. Envie o CSV novamente.";
            return RedirectToAction(nameof(Importar));
        }

        TempData["Success"] = $"{lote.Novos.Count} membro(s) cadastrado(s) em {lote.Congregacao}.";
        return RedirectToAction(nameof(Importar));
    }

    private async Task<ImportacaoMembrosViewModel> MontarImportacaoAsync(int tenantId, CancellationToken cancellationToken)
    {
        var congregacoes = await _db.Tenant.Where(tenant => tenant.Ativo).OrderBy(tenant => tenant.Nome)
            .Select(tenant => new { tenant.Id, tenant.Nome }).ToListAsync(cancellationToken);
        var opcoes = congregacoes.Select(tenant => new SelectListItem(tenant.Nome, tenant.Id.ToString(), tenant.Id == tenantId)).ToList();
        return new(tenantId, congregacoes.FirstOrDefault(tenant => tenant.Id == tenantId)?.Nome, opcoes);
    }

    private sealed record LoteImportacao(Guid Id, string UsuarioId, int TenantId, string Congregacao,
        DateTimeOffset ExpiraEm, IReadOnlyList<MembroImportavel> Novos);
}
