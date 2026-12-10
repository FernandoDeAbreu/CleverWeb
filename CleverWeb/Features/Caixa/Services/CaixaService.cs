using AutoMapper;
using CleverWeb.Data;
using CleverWeb.Data.Reports;
using CleverWeb.Features.Caixa.ViewModels;
using CleverWeb.Features.Contribuicao.ViewModels;
using CleverWeb.Infrastructure.Tenant;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Features.Caixa.Services
{
    public class CaixaService
    {
        private readonly CleverDbContext _context;
        private readonly IMapper _mapper;
        private readonly ITenantAccessor _tenantAccessor;

        public CaixaService(CleverDbContext context, IMapper mapper, ITenantAccessor tenantAccessor)
        {
            _context = context;
            _mapper = mapper;
            _tenantAccessor = tenantAccessor;
        }

        public RelatorioMovimentoCaixaViewModel? ObterDados(int id)
        {
            if (id <= 0)
                return null;

            var movimento = ObterRelatorio(new FiltroMovimentoCaixaViewModel
            {
                CaixaId = id,
                DataInicio = null,
                DataFim = null
            });
            return movimento.Caixa.Id == id ? movimento : null;
        }

        public RelatorioMovimentoCaixaViewModel ObterRelatorio(FiltroMovimentoCaixaViewModel filtro)
        {
            var tenantId = _tenantAccessor.CurrentTenantId ?? 0;

            var contribuicoesQuery = from contribuicao in _context.Contribuicao
                                     where contribuicao.CaixaID == filtro.CaixaId && contribuicao.MotivoExclusao == null
                                     join membro in _context.Membro on contribuicao.MembroId equals membro.Id into membros
                                     from membro in membros.DefaultIfEmpty()
                                     select new
                                     {
                                         contribuicao.Id,
                                         Data = contribuicao.DataPagamento,
                                         Descricao = "Contribuição - " + contribuicao.TipoContribuicao,
                                         contribuicao.Valor,
                                         Tipo = "Entrada",
                                         contribuicao.TipoContribuicao,
                                         FormaPagto = (FormaPagto?)contribuicao.FormaPagto,
                                         Origem = membro != null ? membro.Nome : "Membro indisponível"
                                     };

            var despesasQuery = from despesa in _context.DespesasPagas
                                where despesa.CaixaId == filtro.CaixaId
                                join fornecedor in _context.Fornecedor on despesa.FornecedorId equals fornecedor.Id into fornecedores
                                from fornecedor in fornecedores.DefaultIfEmpty()
                                select new
                                {
                                    despesa.Id,
                                    Data = despesa.DataPagamento!.Value,
                                    despesa.Descricao,
                                    Valor = -despesa.Valor,
                                    Tipo = "Saída",
                                    TipoContribuicao = despesa.CaixaSaida,
                                    FormaPagto = (FormaPagto?)null,
                                    Origem = fornecedor != null ? fornecedor.Descricao : "Fornecedor indisponível"
                                };

            var movimentoCaixa = contribuicoesQuery
                                              .Concat(despesasQuery)
                                              .Select(m => new MovimentoCaixaViewModel
                                              {
                                                  Id = m.Id,
                                                  Data = m.Data,
                                                  Descricao = m.Descricao,
                                                  Valor = m.Valor,
                                                  Tipo = m.Tipo,
                                                  TipoContribuicao = m.TipoContribuicao,
                                                  FormaPagto = m.FormaPagto,
                                                  Origem = m.Origem
                                              })
                                              .OrderBy(m => m.Descricao).AsQueryable();

            if (filtro.TipoContribuicao.HasValue)
            {
                movimentoCaixa = movimentoCaixa.Where(x => x.TipoContribuicao == filtro.TipoContribuicao);
            }
            if (filtro.DataInicio.HasValue)
            {
                movimentoCaixa = movimentoCaixa.Where(x => x.Data >= filtro.DataInicio);
            }
            if (filtro.DataFim is { } dataFim && dataFim.Date < DateTime.MaxValue.Date)
            {
                var fimExclusivo = dataFim.Date.AddDays(1);
                movimentoCaixa = movimentoCaixa.Where(x => x.Data < fimExclusivo);
            }

            var caixa = _context.Caixa.FirstOrDefault(c => c.Id == filtro.CaixaId && c.TenantId == tenantId);

            return new RelatorioMovimentoCaixaViewModel
            {
                Filtro = filtro,
                Lista = movimentoCaixa,
                Caixa = caixa != null ? _mapper.Map<CaixaViewModel>(caixa) : new CaixaViewModel()
            };
        }

        public async Task<List<ViewModels.CaixaViewModel>> HistoricoCaixa(DateTime? dataInicio = null, DateTime? dataFim = null, Data.Shared.Enums.TipoContribuicao? tipoContribuicao = null)
        {
            var tenantId = _tenantAccessor.CurrentTenantId ?? 0;

            var query = _context.Caixa.Where(c => c.TenantId == tenantId).AsQueryable();

            if (tipoContribuicao.HasValue)
            {
                query = query.Where(c => c.TipoContribuicao == tipoContribuicao.Value);
            }

            if (dataInicio.HasValue)
            {
                query = query.Where(c => c.DtFechamento >= dataInicio.Value.Date);
            }

            if (dataFim is { } fim && fim.Date < DateTime.MaxValue.Date)
            {
                var fimExclusivo = fim.Date.AddDays(1);
                query = query.Where(c => c.DtFechamento < fimExclusivo);
            }

            var caixa = await query.OrderByDescending(c => c.DtFechamento).ToListAsync();

            return _mapper.Map<List<CaixaViewModel>>(caixa);
        }

        public async Task FecharCaixa(FiltroMovimentoCaixaViewModel filtro, int usuarioId)
        {
            if (filtro.CaixaId != 0 || filtro.TipoContribuicao is not { } tipo || !Enum.IsDefined(tipo))
                throw new InvalidOperationException("Selecione um tipo de caixa válido para o fechamento.");
            if (filtro.DataInicio > filtro.DataFim)
                throw new InvalidOperationException("A data inicial deve ser anterior ou igual à data final.");

            await using var transaction = await _context.Database.BeginTransactionAsync();
            var movimentos = ObterRelatorio(filtro).Lista.ToList();
            if (movimentos.Count == 0)
                throw new InvalidOperationException("Não há movimentos pendentes para fechar o caixa.");

            var entradas = movimentos.Where(m => m.Tipo == "Entrada").ToList();
            var saidas = movimentos.Where(m => m.Tipo == "Saída").ToList();
            var receitas = entradas.Sum(m => m.Valor);
            var repasses = ObterRepasses(tipo, receitas);
            var variacaoLancamentos = receitas + saidas.Sum(m => m.Valor);
            var saldoDisponivel = await ObterSaldoAtualAsync(tipo);
            var agora = DateTime.Now;
            var caixa = new Models.Caixa
            {
                TenantId = _tenantAccessor.CurrentTenantId ?? 0,
                DtFechamento = agora,
                DtInicial = filtro.DataInicio ?? agora,
                DtFinal = filtro.DataFim ?? agora,
                SaldoAnterior = saldoDisponivel - variacaoLancamentos,
                SaldoAtual = saldoDisponivel - repasses.Sum(r => r.Valor),
                TipoContribuicao = tipo,
                UsuarioId = usuarioId
            };

            _context.Caixa.Add(caixa);
            await _context.SaveChangesAsync();

            var idsEntradas = entradas.Select(m => m.Id).ToArray();
            var idsSaidas = saidas.Select(m => m.Id).ToArray();
            var contribuicoes = await _context.Contribuicao.Where(c => idsEntradas.Contains(c.Id)).ToListAsync();
            var despesas = await _context.Despesa.Where(d => idsSaidas.Contains(d.Id)).ToListAsync();
            foreach (var contribuicao in contribuicoes)
                contribuicao.CaixaID = caixa.Id;
            foreach (var despesa in despesas)
                despesa.CaixaId = caixa.Id;

            if (repasses.Length > 0)
            {
                var fornecedor = await _context.Fornecedor.OrderBy(f => f.Id)
                    .FirstOrDefaultAsync(f => f.Descricao == "Templo Central");
                if (fornecedor == null)
                {
                    fornecedor = new Models.Fornecedor { Descricao = "Templo Central", TenantId = caixa.TenantId };
                    _context.Fornecedor.Add(fornecedor);
                }

                foreach (var repasse in repasses)
                {
                    _context.Despesa.Add(new Models.Despesa
                    {
                        TenantId = caixa.TenantId,
                        CaixaId = caixa.Id,
                        CaixaSaida = tipo,
                        DataVencimento = agora.Date,
                        DataPagamento = agora,
                        Descricao = repasse.Descricao,
                        Valor = repasse.Valor,
                        Fornecedor = fornecedor,
                        GeradaNoFechamento = true
                    });
                }
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        private static (string Descricao, decimal Valor)[] ObterRepasses(TipoContribuicao tipo, decimal receitas) =>
            (tipo, receitas) switch
            {
                (_, 0) => [],
                (TipoContribuicao.Dízimo, _) =>
                [
                    ("10% - Saída para convenção", receitas * 0.10m),
                    ("40% - Saída para sede", receitas * 0.40m),
                    ("30% - Auxílo eclesiástico", receitas * 0.30m)
                ],
                (TipoContribuicao.Missão, _) => [("Secretaria de missões IEADA", receitas)],
                _ => []
            };

        public async Task AjustarSaldoAtual(TipoContribuicao tipo, decimal variacao)
        {
            var caixaAtual = await ObterUltimoCaixaAtivo(tipo);
            if (caixaAtual != null)
                caixaAtual.SaldoAtual += variacao;
        }

        public async Task<decimal> ObterSaldoAtualAsync(TipoContribuicao tipo)
        {
            var caixaAtual = await ObterUltimoCaixaAtivo(tipo);
            if (caixaAtual != null)
                return caixaAtual.SaldoAtual;

            var entradas = await _context.Contribuicao
                .Where(c => c.CaixaID == 0 && c.TipoContribuicao == tipo && c.MotivoExclusao == null)
                .Select(c => c.Valor).ToListAsync();
            var saidas = await _context.DespesasPagas.Where(d => d.CaixaId == 0 && d.CaixaSaida == tipo)
                .Select(d => d.Valor).ToListAsync();
            return entradas.Sum() - saidas.Sum();
        }

        private Task<Models.Caixa?> ObterUltimoCaixaAtivo(TipoContribuicao? tipo, int? ignorarId = null) => _context.Caixa
            .Where(c => c.TipoContribuicao == tipo && !c.Cancelado && c.Id != ignorarId)
            .OrderByDescending(c => c.Id)
            .FirstOrDefaultAsync();

        public async Task CancelarFechamento(int id, string? motivoCancelamento, int? usuarioId)
        {
            var motivo = motivoCancelamento?.Trim();
            if (string.IsNullOrWhiteSpace(motivo) || motivo.Length < 15)
                throw new InvalidOperationException("O motivo do cancelamento deve ser informado e conter no mínimo 15 caracteres.");

            await using var transaction = await _context.Database.BeginTransactionAsync();
            var tenantId = _tenantAccessor.CurrentTenantId ?? 0;
            var caixa = await _context.Caixa
                .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId);

            if (caixa == null)
                throw new InvalidOperationException("Fechamento não encontrado.");

            if (caixa.Cancelado)
                throw new InvalidOperationException("Este fechamento já foi cancelado.");

            var contribuicoes = await _context.Contribuicao
                .Where(c => c.CaixaID == id && c.TenantId == tenantId)
                .ToListAsync();

            foreach (var contribuicao in contribuicoes)
                contribuicao.CaixaID = 0;

            var despesas = await _context.Despesa
                .Where(d => d.CaixaId == id && d.TenantId == tenantId)
                .ToListAsync();

            var despesasAutomaticas = despesas.Where(d => d.GeradaNoFechamento).ToList();
            var caixaVigente = await ObterUltimoCaixaAtivo(caixa.TipoContribuicao);
            var caixaRestante = await ObterUltimoCaixaAtivo(caixa.TipoContribuicao, id);
            if (caixaVigente != null && caixaRestante != null)
            {
                var repassesCancelados = despesasAutomaticas.Where(d => d.DataPagamento.HasValue && d.MotivoExclusao == null)
                    .Sum(d => d.Valor);
                caixaRestante.SaldoAtual = caixaVigente.SaldoAtual + repassesCancelados;
            }

            _context.Despesa.RemoveRange(despesasAutomaticas);

            foreach (var despesa in despesas.Except(despesasAutomaticas))
                despesa.CaixaId = 0;

            caixa.SaldoAtual = caixa.SaldoAnterior;
            caixa.Cancelado = true;
            caixa.DtCancelamento = DateTime.Now;
            caixa.UsuarioCancelamentoId = usuarioId;
            caixa.MotivoCancelamento = motivo;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        public byte[] ExportarPdf(RelatorioMovimentoCaixaViewModel relatorioContribuicao)
        {
            var tenantId = _tenantAccessor.CurrentTenantId ?? 0;
            var tenant = _context.Tenant.FirstOrDefault(t => t.Id == tenantId);
            var document = new RelatorioTemploCentralMovimentoCaixa(
                relatorioContribuicao,
                tenant?.Nome ?? "Tenant",
                tenant?.Endereco ?? string.Empty,
                tenant?.PastorCongregacional ?? string.Empty);

            var pdfBytes = document.GeneratePdf();

            return pdfBytes;
        }
    }
}
