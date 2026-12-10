using AutoMapper;
using CleverWeb.Data;
using CleverWeb.Data.Reports;
using CleverWeb.Features.Caixa.Services;
using CleverWeb.Features.Contribuicao.ViewModels;
using CleverWeb.Infrastructure.Tenant;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using System.Globalization;

namespace CleverWeb.Features.Contribuicao.Services
{
    public class ContribuicaoService
    {
        private readonly CleverDbContext _db;
        private readonly IMapper _mapper;
        private readonly ITenantAccessor _tenantAccessor;
        private readonly CaixaService _caixaService;

        public ContribuicaoService(CleverDbContext db, IMapper mapper, ITenantAccessor tenantAccessor, CaixaService caixaService)
        {
            _db = db;
            _mapper = mapper;
            _tenantAccessor = tenantAccessor;
            _caixaService = caixaService;
        }

        public async Task<int?> Criar(int membroId, ContribuicaoViewModel model)
        {
            await using var transaction = await _db.Database.BeginTransactionAsync();
            if (!await _db.Membro.AnyAsync(m => m.Id == membroId))
                return null;

            if (model.SolicitacaoId is { } solicitacao && solicitacao != Guid.Empty)
            {
                var idExistente = await _db.Contribuicao.Where(c => c.SolicitacaoId == solicitacao)
                    .Select(c => (int?)c.Id).SingleOrDefaultAsync();
                if (idExistente.HasValue)
                    return idExistente;
            }

            var contribuicao = new Models.Contribuicao
            {
                MembroId = membroId,
                SolicitacaoId = model.SolicitacaoId == Guid.Empty ? null : model.SolicitacaoId,
                Valor = model.Valor,
                DataLancamanto = DateTime.UtcNow,
                TipoContribuicao = model.TipoContribuicao,
                FormaPagto = model.FormaPagto,
                DataPagamento = model.DataPagamento
            };
            _db.Contribuicao.Add(contribuicao);
            await _caixaService.AjustarSaldoAtual(contribuicao.TipoContribuicao, contribuicao.Valor);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return contribuicao.Id;
        }

        public RelatorioContribuicaoViewModel ObterRelatorio(FiltroContribuicaoViewModel filtro)
        {
            var query = _db.Contribuicao.Where(c => c.MotivoExclusao == null)
                .Include(c => c.Membro)
                .AsNoTracking()
                .OrderBy(c => c.Membro!.Nome)
                .AsQueryable();

            if (filtro.TipoContribuicao.HasValue)
                query = query.Where(x => x.TipoContribuicao == filtro.TipoContribuicao);
            if (filtro.DataInicio.HasValue)
                query = query.Where(x => x.DataPagamento >= filtro.DataInicio);
            if (filtro.DataFim is { } fim && fim.Date < DateTime.MaxValue.Date)
            {
                var fimExclusivo = fim.Date.AddDays(1);
                query = query.Where(x => x.DataPagamento < fimExclusivo);
            }

            filtro.NomeMembro = string.IsNullOrWhiteSpace(filtro.NomeMembro) ? null : filtro.NomeMembro.Trim();
            var contribuicoes = query.AsEnumerable();
            if (filtro.NomeMembro is { } nome)
            {
                var comparador = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
                const CompareOptions opcoes = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
                contribuicoes = contribuicoes.Where(c => c.Membro is { } membro && comparador.IndexOf(membro.Nome, nome, opcoes) >= 0);
            }

            return new RelatorioContribuicaoViewModel
            {
                Filtro = filtro,
                Lista = _mapper.Map<List<ContribuicaoViewModel>>(contribuicoes)
            };
        }

        public Task<Models.Contribuicao?> ObterComprovante(int id) => _db.Contribuicao
            .AsNoTracking()
            .Include(c => c.Membro)
            .FirstOrDefaultAsync(c => c.Id == id && c.MotivoExclusao == null);

        public async Task<byte[]?> ImprimirComprovante(int id, bool termico = false)
        {
            var contribuicao = await ObterComprovante(id);
            if (contribuicao == null)
                return null;

            var tenant = await _db.Tenant.FirstOrDefaultAsync(t => t.Id == contribuicao.TenantId);
            var document = new ReciboContribuicaoReport(
                contribuicao,
                tenant?.Nome ?? "Tenant",
                tenant?.Endereco ?? string.Empty,
                tenant?.PastorCongregacional ?? string.Empty,
                termico);
            return document.GeneratePdf();
        }

        public async Task Estornar(int id, string? motivo)
        {
            var motivoNormalizado = motivo?.Trim();
            if (string.IsNullOrWhiteSpace(motivoNormalizado) || motivoNormalizado.Length < 15)
                throw new InvalidOperationException("O motivo do estorno deve ser informado e conter no mínimo 15 caracteres.");

            await using var transaction = await _db.Database.BeginTransactionAsync();
            var tenantId = _tenantAccessor.CurrentTenantId ?? 0;
            var contribuicao = await _db.Contribuicao
                .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId);

            if (contribuicao == null)
                throw new InvalidOperationException("Contribuição não encontrada.");

            if (!string.IsNullOrWhiteSpace(contribuicao.MotivoExclusao))
                throw new InvalidOperationException("Esta contribuição já foi estornada.");

            if (contribuicao.CaixaID > 0)
                throw new InvalidOperationException("Não é possível estornar uma contribuição vinculada a um caixa já fechado. Cancele o fechamento do caixa primeiro.");

            await _caixaService.AjustarSaldoAtual(contribuicao.TipoContribuicao, -contribuicao.Valor);
            contribuicao.MotivoExclusao = motivoNormalizado;
            contribuicao.DataExclusao = DateTime.Now;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        public byte[] ExportarPdf(RelatorioContribuicaoViewModel relatorioContribuicao)
        {
            var tenantId = _tenantAccessor.CurrentTenantId ?? 0;
            var tenant = _db.Tenant.FirstOrDefault(t => t.Id == tenantId);
            var document = new RelatorioTemploCentral(
                relatorioContribuicao,
                tenant?.Nome ?? "Tenant",
                tenant?.Endereco ?? string.Empty,
                tenant?.PastorCongregacional ?? string.Empty);

            var pdfBytes = document.GeneratePdf();

            return pdfBytes;
        }
    }
}
