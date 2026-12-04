using CleverWeb.Data;
using CleverWeb.Features.Caixa.Services;
using CleverWeb.Features.Despesa.ViewModels;
using CleverWeb.Infrastructure.Tenant;
using CleverWeb.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Features.Despesa.Services;

public class DespesaService(CleverDbContext db, ITenantAccessor tenantAccessor, CaixaService caixaService)
{
    public Task<List<SelectListItem>> FornecedoresAsync() => db.Fornecedor.OrderBy(f => f.Descricao)
        .Select(f => new SelectListItem { Value = f.Id.ToString(), Text = f.Descricao })
        .ToListAsync();

    public async Task<DespesaViewModel> Create() => new()
    {
        SolicitacaoId = Guid.NewGuid(),
        DataVencimento = DateTime.Today,
        DataPagamento = DateTime.Today,
        FornecedorList = await FornecedoresAsync()
    };

    public async Task<bool> Create(DespesaViewModel model)
    {
        var vencimento = ValidarLancamento(model);
        var pagamento = model.Paga ? ObterDataPagamento(model.DataPagamento) : (DateTime?)null;

        await using var transaction = await db.Database.BeginTransactionAsync();
        var solicitacao = model.SolicitacaoId == Guid.Empty ? null : model.SolicitacaoId;
        if (solicitacao.HasValue && await db.Despesa.AnyAsync(d => d.SolicitacaoId == solicitacao))
            return true;

        if (!await db.Fornecedor.AnyAsync(f => f.Id == model.FornecedorId))
            return false;

        var lancamentos = model.TipoRepeticao switch
        {
            TipoRepeticaoDespesa.Parcelada => CriarParcelas(model, vencimento),
            TipoRepeticaoDespesa.Fixa => new[] { CriarFixa(model, vencimento) },
            TipoRepeticaoDespesa.Única => new[] { CriarLancamento(model, vencimento) },
            _ => throw new InvalidOperationException("Selecione um tipo de repetição válido.")
        };

        var primeira = lancamentos[0];
        primeira.SolicitacaoId = solicitacao;
        primeira.DataPagamento = pagamento;
        db.Despesa.AddRange(lancamentos);
        if (pagamento.HasValue)
            await caixaService.AjustarSaldoAtual(primeira.CaixaSaida, -primeira.Valor);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    public async Task<bool> EditarAsync(int id, DespesaViewModel model)
    {
        var vencimento = ValidarLancamento(model);
        var pagamento = model.Paga ? ObterDataPagamento(model.DataPagamento) : (DateTime?)null;

        await using var transaction = await db.Database.BeginTransactionAsync();
        var despesa = await ObterEditavelAsync(id);
        if (!await db.Fornecedor.AnyAsync(f => f.Id == model.FornecedorId))
            return false;

        await AplicarPagamentoAsync(despesa, model.CaixaSaida, model.Valor, pagamento);
        despesa.Descricao = model.Descricao.Trim();
        despesa.FornecedorId = model.FornecedorId;
        despesa.DataVencimento = vencimento;

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    public async Task AtualizarPagamentoAsync(int id, bool paga, DateTime? dataPagamento)
    {
        var pagamento = paga ? ObterDataPagamento(dataPagamento) : (DateTime?)null;

        await using var transaction = await db.Database.BeginTransactionAsync();
        var despesa = await ObterEditavelAsync(id);
        await AplicarPagamentoAsync(despesa, despesa.CaixaSaida, despesa.Valor, pagamento);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task Estornar(int id, string? motivo)
    {
        var motivoNormalizado = motivo?.Trim();
        if (string.IsNullOrWhiteSpace(motivoNormalizado) || motivoNormalizado.Length is < 15 or > 500)
            throw new InvalidOperationException("Informe um motivo de estorno entre 15 e 500 caracteres.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var despesa = await ObterEditavelAsync(id);
        if (despesa.DataPagamento.HasValue)
            await caixaService.AjustarSaldoAtual(despesa.CaixaSaida, despesa.Valor);

        despesa.MotivoExclusao = motivoNormalizado;
        despesa.DataExclusao = DateTime.Now;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private async Task AplicarPagamentoAsync(Models.Despesa despesa, TipoContribuicao caixa, decimal valor, DateTime? pagamento)
    {
        var valorAnterior = despesa.DataPagamento.HasValue ? despesa.Valor : 0;
        var valorNovo = pagamento.HasValue ? valor : 0;
        if (despesa.CaixaSaida == caixa)
        {
            if (valorAnterior != valorNovo)
                await caixaService.AjustarSaldoAtual(caixa, valorAnterior - valorNovo);
        }
        else
        {
            if (valorAnterior != 0)
                await caixaService.AjustarSaldoAtual(despesa.CaixaSaida, valorAnterior);
            if (valorNovo != 0)
                await caixaService.AjustarSaldoAtual(caixa, -valorNovo);
        }

        despesa.CaixaSaida = caixa;
        despesa.Valor = valor;
        despesa.DataPagamento = pagamento;
    }

    private async Task<Models.Despesa> ObterEditavelAsync(int id)
    {
        var despesa = await db.Despesa.SingleOrDefaultAsync(d => d.Id == id);
        if (despesa == null || despesa.MotivoExclusao != null)
            throw new InvalidOperationException("Despesa indisponível ou já estornada.");

        if (despesa.CaixaId > 0 || despesa.GeradaNoFechamento)
            throw new InvalidOperationException("A despesa pertence a um caixa fechado. Cancele o fechamento para fazer correções.");

        return despesa;
    }

    private Models.Despesa CriarFixa(DespesaViewModel model, DateTime vencimento)
    {
        var recorrencia = new RecorrenciaDespesa
        {
            TenantId = tenantAccessor.CurrentTenantId ?? 0,
            Descricao = model.Descricao.Trim(),
            Valor = model.Valor,
            FornecedorId = model.FornecedorId,
            CaixaSaida = model.CaixaSaida,
            DiaVencimento = vencimento.Day,
            ProximoVencimento = RecorrenciaDespesaService.VencimentoNoProximoMes(vencimento, vencimento.Day)
        };
        return RecorrenciaDespesaService.CriarOcorrencia(recorrencia, vencimento);
    }

    private static Models.Despesa[] CriarParcelas(DespesaViewModel model, DateTime primeiroVencimento)
    {
        var quantidade = model.QuantidadeParcelas ?? 0;
        var totalCentavos = (int)(model.Valor * 100m);
        var mesesRestantes = (9999 - primeiroVencimento.Year) * 12 + 13 - primeiroVencimento.Month;
        if (quantidade < 2 || quantidade > totalCentavos || quantidade > mesesRestantes)
            throw new InvalidOperationException("Informe uma quantidade de parcelas que permita vencimentos válidos e pelo menos um centavo por parcela.");

        var centavosPorParcela = totalCentavos / quantidade;
        var parcelas = new Models.Despesa[quantidade];
        for (var i = 0; i < parcelas.Length; i++)
        {
            var vencimento = RecorrenciaDespesaService.VencimentoNoMes(primeiroVencimento.AddMonths(i), primeiroVencimento.Day);
            var parcela = CriarLancamento(model, vencimento);
            parcela.NumeroParcela = i + 1;
            parcela.QuantidadeParcelas = quantidade;
            var centavos = i == quantidade - 1
                ? totalCentavos - centavosPorParcela * i
                : centavosPorParcela;
            parcela.Valor = centavos / 100m;
            parcelas[i] = parcela;
        }
        return parcelas;
    }

    private static Models.Despesa CriarLancamento(DespesaViewModel model, DateTime vencimento) => new()
    {
        Descricao = model.Descricao.Trim(),
        Valor = model.Valor,
        DataVencimento = vencimento,
        CaixaSaida = model.CaixaSaida,
        FornecedorId = model.FornecedorId,
        TipoRepeticao = model.TipoRepeticao
    };

    private static DateTime ValidarLancamento(DespesaViewModel model)
    {
        if (model.DataVencimento is not { } vencimento || vencimento == DateTime.MinValue)
            throw new InvalidOperationException("Informe uma data de vencimento válida.");

        if (model.Valor is < 0.01m or > 999999.99m || decimal.Round(model.Valor, 2) != model.Valor)
            throw new InvalidOperationException("Informe um valor válido em reais, com até duas casas decimais.");

        if (!Enum.IsDefined(model.CaixaSaida) || string.IsNullOrWhiteSpace(model.Descricao))
            throw new InvalidOperationException("Informe uma descrição e um caixa válidos.");

        return vencimento.Date;
    }

    private static DateTime ObterDataPagamento(DateTime? data)
    {
        var pagamento = data?.Date ?? DateTime.Today;
        if (pagamento == DateTime.MinValue || pagamento > DateTime.Today)
            throw new InvalidOperationException("Informe uma data de pagamento válida, de hoje ou anterior.");

        return pagamento;
    }
}
