using CleverWeb.Data;
using CleverWeb.Features.Despesa.ViewModels;
using CleverWeb.Models;
using Microsoft.EntityFrameworkCore;
using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Features.Despesa.Services;

public class RecorrenciaDespesaService(CleverDbContext db)
{
    public async Task GerarVencidasAsync(DateTime ate, CancellationToken cancellationToken = default)
    {
        var vencidas = db.RecorrenciaDespesa.Where(r => r.ProximoVencimento <= ate.Date);
        if (!await vencidas.AnyAsync(cancellationToken))
            return;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var recorrencia in await vencidas.ToListAsync(cancellationToken))
            GerarAte(recorrencia, ate);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<List<DespesaViewModel>> PreverAsync(DateOnly inicio, DateOnly fim, CancellationToken cancellationToken)
    {
        var primeiroDia = inicio.ToDateTime(TimeOnly.MinValue);
        var ultimoDia = fim.ToDateTime(TimeOnly.MinValue);
        var recorrencias = await db.RecorrenciaDespesa.AsNoTracking().Include(r => r.Fornecedor)
            .Where(r => r.ProximoVencimento <= ultimoDia)
            .ToListAsync(cancellationToken);

        var previsoes = new List<DespesaViewModel>();
        foreach (var recorrencia in recorrencias)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var vencimento = recorrencia.ProximoVencimento;
            if (vencimento < primeiroDia)
            {
                vencimento = VencimentoNoMes(primeiroDia, recorrencia.DiaVencimento);
                if (vencimento < primeiroDia)
                    vencimento = VencimentoNoProximoMes(primeiroDia, recorrencia.DiaVencimento);
            }

            for (; vencimento is { } data && data <= ultimoDia; vencimento = VencimentoNoProximoMes(data, recorrencia.DiaVencimento))
            {
                previsoes.Add(new DespesaViewModel
                {
                    Prevista = true,
                    RecorrenciaId = recorrencia.Id,
                    TipoRepeticao = TipoRepeticaoDespesa.Fixa,
                    DataVencimento = data,
                    Descricao = recorrencia.Descricao,
                    Valor = recorrencia.Valor,
                    CaixaSaida = recorrencia.CaixaSaida,
                    FornecedorId = recorrencia.FornecedorId,
                    Fornecedor = recorrencia.Fornecedor
                });
            }
        }

        return previsoes;
    }

    public async Task AtualizarAsync(RecorrenciaDespesaViewModel model)
    {
        if (model.DiaVencimento is < 1 or > 31 || model.Valor <= 0 || decimal.Round(model.Valor, 2) != model.Valor
            || !Enum.IsDefined(model.CaixaSaida) || string.IsNullOrWhiteSpace(model.Descricao))
            throw new InvalidOperationException("Informe a descrição, o valor em centavos, o caixa e um dia válido para o vencimento.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var recorrencia = await ObterAtivaAsync(model.Id);
        if (!await db.Fornecedor.AnyAsync(f => f.Id == model.FornecedorId))
            throw new InvalidOperationException("Selecione um fornecedor da igreja atual.");

        GerarAte(recorrencia, DateTime.Today);
        recorrencia.Descricao = model.Descricao.Trim();
        recorrencia.Valor = model.Valor;
        recorrencia.CaixaSaida = model.CaixaSaida;
        recorrencia.FornecedorId = model.FornecedorId;
        recorrencia.DiaVencimento = model.DiaVencimento;
        if (recorrencia.ProximoVencimento is { } proximo)
            recorrencia.ProximoVencimento = VencimentoNoMes(proximo, model.DiaVencimento);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task EncerrarAsync(int id)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var recorrencia = await ObterAtivaAsync(id);
        GerarAte(recorrencia, DateTime.Today);
        recorrencia.ProximoVencimento = null;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    internal static Models.Despesa CriarOcorrencia(RecorrenciaDespesa recorrencia, DateTime vencimento) => new()
    {
        TenantId = recorrencia.TenantId,
        Recorrencia = recorrencia,
        TipoRepeticao = TipoRepeticaoDespesa.Fixa,
        Descricao = recorrencia.Descricao,
        Valor = recorrencia.Valor,
        CaixaSaida = recorrencia.CaixaSaida,
        FornecedorId = recorrencia.FornecedorId,
        DataVencimento = vencimento.Date
    };

    internal static DateTime VencimentoNoMes(DateTime mes, int dia) =>
        new(mes.Year, mes.Month, Math.Min(dia, DateTime.DaysInMonth(mes.Year, mes.Month)));

    internal static DateTime? VencimentoNoProximoMes(DateTime data, int dia) =>
        data.Year == 9999 && data.Month == 12 ? null : VencimentoNoMes(data.AddMonths(1), dia);

    private async Task<RecorrenciaDespesa> ObterAtivaAsync(int id)
    {
        var recorrencia = await db.RecorrenciaDespesa.SingleOrDefaultAsync(r => r.Id == id);
        return recorrencia is { ProximoVencimento: not null }
            ? recorrencia
            : throw new InvalidOperationException("Recorrência encerrada ou indisponível.");
    }

    private void GerarAte(RecorrenciaDespesa recorrencia, DateTime ate)
    {
        while (recorrencia.ProximoVencimento is { } vencimento && vencimento <= ate.Date)
        {
            db.Despesa.Add(CriarOcorrencia(recorrencia, vencimento));
            recorrencia.ProximoVencimento = VencimentoNoProximoMes(vencimento, recorrencia.DiaVencimento);
        }
    }
}
