using AutoMapper;
using CleverWeb.Data;
using CleverWeb.Features.Caixa.Services;
using CleverWeb.Features.Despesa.ViewModels;
using CleverWeb.Infrastructure.Tenant;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace CleverWeb.Features.Despesa.Services
{
    public class DespesaService
    {
        private readonly CleverDbContext _db;
        private readonly ITenantAccessor _tenantAccessor;
        private readonly CaixaService _caixaService;

        public DespesaService(CleverDbContext cleverDbContext, ITenantAccessor tenantAccessor, CaixaService caixaService)
        {
            _db = cleverDbContext;
            _tenantAccessor = tenantAccessor;
            _caixaService = caixaService;
        }

        public async Task<DespesaViewModel> Create()
        {
            var tenantId = _tenantAccessor.CurrentTenantId ?? 0;

            var model = new DespesaViewModel
            {
                SolicitacaoId = Guid.NewGuid(),
                FornecedorList = await _db.Fornecedor
                    .Where(f => f.TenantId == tenantId)
                    .Select(c => new SelectListItem
                    {
                        Value = c.Id.ToString(),
                        Text = c.Descricao
                    })
                    .ToListAsync()
            };

            return model;
        }

        public async Task<bool> Create(DespesaViewModel model)
        {
            await using var transaction = await _db.Database.BeginTransactionAsync();
            if (!await _db.Fornecedor.AnyAsync(f => f.Id == model.FornecedorId))
                return false;

            if (model.SolicitacaoId is { } solicitacao && solicitacao != Guid.Empty
                && await _db.Despesa.AnyAsync(d => d.SolicitacaoId == solicitacao))
                return true;

            var entidade = new Models.Despesa
            {
                Descricao = model.Descricao,
                Valor = model.Valor,
                DataPagamento = model.DataPagamento,
                CaixaSaida = model.CaixaSaida,
                FornecedorId = model.FornecedorId,
                SolicitacaoId = model.SolicitacaoId == Guid.Empty ? null : model.SolicitacaoId
            };
            _db.Despesa.Add(entidade);
            await _caixaService.AjustarSaldoAtual(entidade.CaixaSaida, -entidade.Valor);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return true;
        }

        public async Task Estornar(int id, string? motivo)
        {
            var motivoNormalizado = motivo?.Trim();
            if (string.IsNullOrWhiteSpace(motivoNormalizado) || motivoNormalizado.Length < 15)
                throw new InvalidOperationException("O motivo do estorno deve ser informado e conter no mínimo 15 caracteres.");

            await using var transaction = await _db.Database.BeginTransactionAsync();
            var tenantId = _tenantAccessor.CurrentTenantId ?? 0;
            var despesa = await _db.Despesa
                .FirstOrDefaultAsync(d => d.Id == id && d.TenantId == tenantId);

            if (despesa == null)
                throw new InvalidOperationException("Despesa não encontrada.");

            if (!string.IsNullOrWhiteSpace(despesa.MotivoExclusao))
                throw new InvalidOperationException("Esta despesa já foi estornada.");

            if (despesa.GeradaNoFechamento)
                throw new InvalidOperationException("Despesas geradas pelo fechamento devem ser estornadas pelo cancelamento do fechamento.");

            if (despesa.CaixaId > 0)
                throw new InvalidOperationException("Não é possível estornar uma despesa vinculada a um caixa já fechado. Cancele o fechamento do caixa primeiro.");

            await _caixaService.AjustarSaldoAtual(despesa.CaixaSaida, despesa.Valor);
            despesa.MotivoExclusao = motivoNormalizado;
            despesa.DataExclusao = DateTime.Now;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
    }
}
