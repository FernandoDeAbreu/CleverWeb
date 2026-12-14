using Microsoft.AspNetCore.Mvc.Rendering;

namespace CleverWeb.Features.Membro.ViewModels;

public sealed record MembroImportavel(int Linha, string Nome, DateTime Nascimento, string Telefone);

public sealed record PendenciaImportacaoMembro(int Linha, string Nome, string Motivo);

public sealed record PreviaImportacaoMembros(
    IReadOnlyList<MembroImportavel> Novos, IReadOnlyList<PendenciaImportacaoMembro> Pendencias);

public sealed record ImportacaoMembrosViewModel(
    int TenantId, string? Congregacao, IReadOnlyList<SelectListItem> Congregacoes,
    PreviaImportacaoMembros? Previa = null, Guid? LoteId = null);
