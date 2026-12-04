using System.Security.Claims;
using CleverWeb.Data;
using CleverWeb.Features.Caixa.Services;
using CleverWeb.Features.Contribuicao;
using CleverWeb.Features.Contribuicao.Services;
using CleverWeb.Features.Contribuicao.ViewModels;
using CleverWeb.Features.Dashboard.ViewModels;
using CleverWeb.Features.Home;
using CleverWeb.Features.Despesa.Services;
using CleverWeb.Features.Despesa.ViewModels;
using CleverWeb.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Tests;

public class FinanceiroTests
{
    [Fact]
    public async Task ReenvioDosLancamentosPersisteUmaVezEAjustaSaldoUmaVez()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var membro = new Membro { Nome = "Membro" };
        var fornecedor = new Fornecedor { Descricao = "Fornecedor" };
        db.AddRange(membro, fornecedor, new Caixa { TipoContribuicao = TipoContribuicao.Oferta, SaldoAtual = 100m });
        await db.SaveChangesAsync();

        var (contribuicoes, despesas, _) = Servicos(db);
        var contribuicao = new ContribuicaoViewModel { Valor = 35.50m, TipoContribuicao = TipoContribuicao.Oferta, SolicitacaoId = Guid.NewGuid() };
        var despesa = new DespesaViewModel { Valor = 6.40m, CaixaSaida = TipoContribuicao.Oferta, FornecedorId = fornecedor.Id, SolicitacaoId = Guid.NewGuid() };
        var contribuicaoId = await contribuicoes.Criar(membro.Id, contribuicao);
        Assert.NotNull(contribuicaoId);
        Assert.Equal(contribuicaoId, await contribuicoes.Criar(membro.Id, contribuicao));
        Assert.True(await despesas.Create(despesa));
        Assert.True(await despesas.Create(despesa));

        await using var confirmado = banco.Abrir(1);
        Assert.Single(await confirmado.Contribuicao.ToListAsync());
        Assert.Single(await confirmado.Despesa.ToListAsync());
        Assert.Equal(129.10m, await confirmado.Caixa.Select(c => c.SaldoAtual).SingleAsync());
    }

    [Fact]
    public async Task EstornoExcluiDespesaDoFechamentoEReenvioNaoMudaSaldo()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var fornecedor = new Fornecedor { Descricao = "Fornecedor" };
        var despesa = new Despesa { Fornecedor = fornecedor, Valor = 10, CaixaSaida = TipoContribuicao.Oferta, DataPagamento = DateTime.Today };
        var caixa = new Caixa { TipoContribuicao = TipoContribuicao.Oferta, SaldoAtual = 90m };
        db.AddRange(despesa, caixa);
        await db.SaveChangesAsync();
        var (_, despesas, caixas) = Servicos(db);

        await despesas.Estornar(despesa.Id, "Pagamento registrado em duplicidade");
        await Assert.ThrowsAsync<InvalidOperationException>(() => despesas.Estornar(despesa.Id, "Pagamento registrado em duplicidade"));

        Assert.Equal(100m, await db.Caixa.Select(c => c.SaldoAtual).SingleAsync());
        Assert.Empty(caixas.ObterRelatorio(Filtro(TipoContribuicao.Oferta)).Lista);
        await Assert.ThrowsAsync<InvalidOperationException>(() => caixas.FecharCaixa(Filtro(TipoContribuicao.Oferta), usuarioId: 7));
    }

    [Fact]
    public async Task FechamentoVinculaMovimentosGeraRepassesNaIgrejaEDescartaReenvio()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var contribuicao = await CriarDizimo(db);
        var (_, _, caixas) = Servicos(db);

        await caixas.FecharCaixa(Filtro(TipoContribuicao.Dízimo), usuarioId: 7);
        await Assert.ThrowsAsync<InvalidOperationException>(() => caixas.FecharCaixa(Filtro(TipoContribuicao.Dízimo), usuarioId: 7));

        var caixa = await db.Caixa.SingleAsync();
        Assert.Equal(20m, caixa.SaldoAtual);
        Assert.Equal(7, caixa.UsuarioId);
        Assert.Equal(caixa.Id, contribuicao.CaixaID);
        var repasses = await db.Despesa.Include(d => d.Fornecedor).ToListAsync();
        Assert.Equal(3, repasses.Count);
        Assert.Equal(80m, repasses.Sum(d => d.Valor));
        Assert.All(repasses, d =>
        {
            Assert.True(d.GeradaNoFechamento);
            Assert.Equal(caixa.Id, d.CaixaId);
            Assert.Equal(1, d.Fornecedor?.TenantId);
        });

        await caixas.CancelarFechamento(caixa.Id, "Fechamento cancelado para conferência", usuarioId: 7);
        Assert.True(caixa.Cancelado);
        Assert.Equal(0, contribuicao.CaixaID);
        Assert.Empty(await db.Despesa.ToListAsync());
    }

    [Fact]
    public async Task FalhaAoGravarRepassesDesfazCaixaEVinculos()
    {
        using var banco = new BancoTeste(interceptors: [new FalhaAoPersistirRepasses()]);
        await using var db = banco.Abrir(1);
        var contribuicao = await CriarDizimo(db);
        var (_, _, caixas) = Servicos(db);

        await Assert.ThrowsAsync<InvalidOperationException>(() => caixas.FecharCaixa(Filtro(TipoContribuicao.Dízimo), usuarioId: 7));

        await using var confirmado = banco.Abrir(1);
        Assert.Empty(await confirmado.Caixa.ToListAsync());
        Assert.Empty(await confirmado.Despesa.ToListAsync());
        Assert.Empty(await confirmado.Fornecedor.ToListAsync());
        Assert.Equal(0, (await confirmado.Contribuicao.SingleAsync(c => c.Id == contribuicao.Id)).CaixaID);
    }

    [Fact]
    public async Task ReciboDisponivelGeraPdfEReciboEstornadoRetorna404()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var contribuicao = await CriarDizimo(db);
        var (contribuicoes, _, _) = Servicos(db);
        var controller = new ContribuicaoController(contribuicoes, db, BancoTeste.Mapper, new AcessoTeste(1));

        var pdf = Assert.IsType<FileContentResult>(await controller.ImprimirComprovante(contribuicao.Id));
        Assert.Equal("application/pdf", pdf.ContentType);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(pdf.FileContents, 0, 5));

        await contribuicoes.Estornar(contribuicao.Id, "Lançamento registrado em duplicidade");
        Assert.IsType<NotFoundResult>(await controller.ImprimirComprovante(contribuicao.Id));
        Assert.IsType<NotFoundResult>(await controller.Comprovante(contribuicao.Id));
        Assert.IsType<NotFoundResult>(await controller.ImprimirComprovante(0));
    }

    [Fact]
    public async Task PainelMostraSaldoDaMissaoDoUltimoCaixaAtivo()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        db.Caixa.AddRange(
            new Caixa { Id = 1, TipoContribuicao = TipoContribuicao.Missão, SaldoAtual = 25.75m },
            new Caixa { Id = 2, TipoContribuicao = TipoContribuicao.Missão, SaldoAtual = 10m, Cancelado = true });
        await db.SaveChangesAsync();
        var (_, _, caixas) = Servicos(db);
        var controller = new DashboardController(db, BancoTeste.Mapper, caixas)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("tenant_id", "1") }, "Teste"))
                }
            }
        };

        var view = Assert.IsType<ViewResult>(await controller.Index());
        Assert.Equal(25.75m, Assert.IsType<DashboardViewModel>(view.Model).SaldoCaixaMissao);
    }

    [Fact]
    public async Task MigracaoMantemLancamentosAnterioresSemIdentificadorDeSolicitacao()
    {
        using var banco = new BancoTeste(criarEsquema: false);
        await using var db = banco.Abrir(1);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20260912193145_AdicionarDadosRelatorioIgreja");
        var membroId = await db.Membro.OrderBy(m => m.Id).Select(m => m.Id).FirstAsync();
        var fornecedorId = await db.Fornecedor.OrderBy(f => f.Id).Select(f => f.Id).FirstAsync();
        var hoje = DateTime.Today;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Contribuicao (TenantId, MembroId, Valor, FormaPagto, TipoContribuicao,
                DataPagamento, DataLancamanto, DataExclusao, CaixaID)
            VALUES (1, {membroId}, {55.90m}, 1, {(int)TipoContribuicao.Oferta}, {hoje}, {hoje}, {hoje}, 0)
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Despesa (TenantId, FornecedorId, Descricao, Valor, DataPagamento, CaixaSaida,
                DataExclusao, CaixaId, GeradaNoFechamento)
            VALUES (1, {fornecedorId}, 'Despesa anterior', {4.90m}, {hoje}, {(int)TipoContribuicao.Oferta}, {hoje}, 0, 0)
            """);

        await migrator.MigrateAsync();

        var contribuicao = await db.Contribuicao.SingleAsync(c => c.Valor == 55.90m);
        var despesa = await db.Despesa.SingleAsync(d => d.Descricao == "Despesa anterior");
        Assert.Null(contribuicao.SolicitacaoId);
        Assert.Null(despesa.SolicitacaoId);
        Assert.Equal(4.90m, despesa.Valor);
    }

    [Fact]
    public async Task MovimentoLegadoMantemValorQuandoFornecedorNaoEstaNaIgreja()
    {
        using var banco = new BancoTeste();
        await using var igrejaB = banco.Abrir(2);
        var fornecedor = new Fornecedor { Descricao = "Fornecedor da igreja B" };
        igrejaB.Fornecedor.Add(fornecedor);
        await igrejaB.SaveChangesAsync();

        await using var db = banco.Abrir(1);
        var hoje = DateTime.Today;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Despesa (TenantId, FornecedorId, Descricao, Valor, DataPagamento, CaixaSaida,
                DataExclusao, CaixaId, GeradaNoFechamento)
            VALUES (1, {fornecedor.Id}, 'Repasse histórico', {14.90m}, {hoje}, {(int)TipoContribuicao.Oferta}, {hoje}, 0, 1)
            """);

        var (_, _, caixas) = Servicos(db);
        var movimento = Assert.Single(caixas.ObterRelatorio(Filtro(TipoContribuicao.Oferta)).Lista);
        Assert.Equal(-14.90m, movimento.Valor);
        Assert.Equal("Fornecedor indisponível", movimento.Origem);
    }

    private static FiltroMovimentoCaixaViewModel Filtro(TipoContribuicao tipo) => new()
    {
        TipoContribuicao = tipo,
        DataInicio = null,
        DataFim = null
    };

    private static async Task<Contribuicao> CriarDizimo(CleverDbContext db)
    {
        var contribuicao = new Contribuicao
        {
            Membro = new Membro { Nome = "Membro" },
            Valor = 100m,
            TipoContribuicao = TipoContribuicao.Dízimo,
            DataPagamento = DateTime.Today
        };
        db.Contribuicao.Add(contribuicao);
        await db.SaveChangesAsync();
        return contribuicao;
    }

    private static (ContribuicaoService, DespesaService, CaixaService) Servicos(CleverDbContext db)
    {
        var acesso = new AcessoTeste(1);
        var caixa = new CaixaService(db, BancoTeste.Mapper, acesso);
        return (new ContribuicaoService(db, BancoTeste.Mapper, acesso, caixa), new DespesaService(db, acesso, caixa), caixa);
    }

    private sealed class FalhaAoPersistirRepasses : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<Despesa>().Any(e => e.State == EntityState.Added && e.Entity.GeradaNoFechamento))
                throw new InvalidOperationException("Falha simulada ao gravar o repasse.");

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
