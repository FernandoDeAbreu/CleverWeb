using System.Security.Claims;
using CleverWeb.Data;
using CleverWeb.Features.Caixa;
using CleverWeb.Features.Caixa.Services;
using CleverWeb.Features.Caixa.ViewModels;
using CleverWeb.Features.Contribuicao;
using CleverWeb.Features.Contribuicao.Services;
using CleverWeb.Features.Contribuicao.ViewModels;
using CleverWeb.Features.Dashboard.ViewModels;
using CleverWeb.Features.Home;
using CleverWeb.Features.Despesa.Services;
using CleverWeb.Features.Despesa.ViewModels;
using CleverWeb.Features.Shared;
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
        var despesa = new DespesaViewModel
        {
            Descricao = "Despesa",
            Valor = 6.40m,
            CaixaSaida = TipoContribuicao.Oferta,
            FornecedorId = fornecedor.Id,
            SolicitacaoId = Guid.NewGuid(),
            DataVencimento = DateTime.Today,
            Paga = true
        };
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
    public async Task HistoricoFiltraPeloPagamentoEPaginaTodoOPeriodo()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var membro = new Membro { Nome = "Membro" };
        var janeiro = new DateTime(2027, 1, 1);
        var fevereiro = janeiro.AddMonths(1);
        db.Contribuicao.AddRange(Enumerable.Range(1, 20).Select(numero => new Contribuicao
        {
            Membro = membro, Valor = numero, DataPagamento = janeiro, DataLancamanto = janeiro.AddMinutes(numero)
        }));
        var fimDoMes = new Contribuicao
        {
            Membro = membro, Valor = 50m, DataPagamento = fevereiro.AddTicks(-1), DataLancamanto = fevereiro
        };
        db.Contribuicao.AddRange(fimDoMes,
            new Contribuicao { Membro = membro, DataPagamento = janeiro.AddTicks(-1), DataLancamanto = janeiro },
            new Contribuicao { Membro = membro, DataPagamento = fevereiro, DataLancamanto = fevereiro },
            new Contribuicao { Membro = membro, DataPagamento = janeiro, MotivoExclusao = "Pagamento estornado" });
        await db.SaveChangesAsync();

        var (contribuicoes, _, _) = Servicos(db);
        var controller = new ContribuicaoController(contribuicoes, db, BancoTeste.Mapper, new AcessoTeste(1));
        var primeiraPagina = Assert.IsType<HistoricoContribuicoesViewModel>(Assert.IsType<ViewResult>(
            await controller.Index(mes: "2027-01")).Model);
        Assert.Equal(21, primeiraPagina.TotalRegistros);
        Assert.Equal(20, primeiraPagina.Itens.Count);
        Assert.Equal(fimDoMes.Id, primeiraPagina.Itens[0].Id);

        var segundaPagina = Assert.IsType<HistoricoContribuicoesViewModel>(Assert.IsType<ViewResult>(
            await controller.Index(mes: "2027-01", pagina: 2)).Model);
        Assert.Equal(2, segundaPagina.TotalPaginas);
        Assert.Equal(1m, Assert.Single(segundaPagina.Itens).Valor);

        var ultimoDia = new DateOnly(2027, 1, 31);
        var diario = Assert.IsType<HistoricoContribuicoesViewModel>(Assert.IsType<ViewResult>(
            await controller.Index(periodo: IntervaloPeriodo.Diario, data: ultimoDia)).Model);
        Assert.Equal(fimDoMes.Id, Assert.Single(diario.Itens).Id);

        var personalizado = Assert.IsType<HistoricoContribuicoesViewModel>(Assert.IsType<ViewResult>(
            await controller.Index(periodo: IntervaloPeriodo.Personalizado, inicio: ultimoDia, fim: ultimoDia.AddDays(1))).Model);
        Assert.Equal(2, personalizado.TotalRegistros);
        Assert.IsType<BadRequestObjectResult>(await controller.Index(periodo: IntervaloPeriodo.Personalizado,
            inicio: ultimoDia, fim: ultimoDia.AddDays(-1)));
    }

    [Fact]
    public async Task FiltrosDeHistoricoDeCaixaERelatorioIncluemTodoOUltimoDia()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var fim = new DateOnly(2027, 1, 31);
        var diaSeguinte = fim.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var ultimoHorario = diaSeguinte.AddTicks(-1);
        var membro = new Membro { Nome = "Membro" };
        var caixa = new Caixa { TipoContribuicao = TipoContribuicao.Oferta, DtFechamento = ultimoHorario };
        var contribuicao = new Contribuicao { Membro = membro, TipoContribuicao = TipoContribuicao.Oferta, DataPagamento = ultimoHorario, Valor = 20m };
        db.AddRange(caixa, new Caixa { TipoContribuicao = TipoContribuicao.Oferta, DtFechamento = diaSeguinte }, contribuicao,
            new Contribuicao { Membro = membro, TipoContribuicao = TipoContribuicao.Oferta, DataPagamento = diaSeguinte, Valor = 50m });
        await db.SaveChangesAsync();

        var (contribuicoes, _, caixas) = Servicos(db);
        var consulta = new ConsultaPeriodo { Periodo = IntervaloPeriodo.Personalizado, Fim = fim };
        var historico = new CaixaController(caixas);
        var caixaFiltrado = Assert.IsType<HistoricoCaixaViewModel>(Assert.IsType<ViewResult>(
            await historico.Index(null, null, TipoContribuicao.Oferta, consulta)).Model);
        Assert.Null(caixaFiltrado.Periodo.Inicio);
        Assert.Equal(caixa.Id, Assert.Single(caixaFiltrado.Itens).Id);

        var controller = new ContribuicaoController(contribuicoes, db, BancoTeste.Mapper, new AcessoTeste(1));
        var relatorio = Assert.IsType<RelatorioContribuicaoViewModel>(Assert.IsType<ViewResult>(
            controller.Relatorio(new FiltroContribuicaoViewModel { TipoContribuicao = TipoContribuicao.Oferta }, consulta)).Model);
        Assert.Equal(contribuicao.Id, Assert.Single(relatorio.Lista).Id);
        Assert.Equal(20m, relatorio.Total);
    }

    [Fact]
    public async Task RelatorioPesquisaParteDoNomeDoMembroComPeriodoETipo()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var joao = new Membro { Nome = "José João da Silva" };
        var maria = new Membro { Nome = "Maria da Silva" };
        var pagamento = new DateTime(2027, 1, 31, 20, 0, 0);
        db.Contribuicao.AddRange(
            new Contribuicao { Membro = joao, DataPagamento = pagamento, TipoContribuicao = TipoContribuicao.Oferta, Valor = 30m },
            new Contribuicao { Membro = maria, DataPagamento = pagamento, TipoContribuicao = TipoContribuicao.Oferta, Valor = 20m },
            new Contribuicao { Membro = joao, DataPagamento = pagamento, TipoContribuicao = TipoContribuicao.Dízimo, Valor = 90m },
            new Contribuicao { Membro = joao, DataPagamento = pagamento.AddDays(1), TipoContribuicao = TipoContribuicao.Oferta, Valor = 80m });
        await db.SaveChangesAsync();

        var (contribuicoes, _, _) = Servicos(db);
        var controller = new ContribuicaoController(contribuicoes, db, BancoTeste.Mapper, new AcessoTeste(1));
        var consulta = new ConsultaPeriodo { Mes = "2027-01" };
        var filtro = new FiltroContribuicaoViewModel { NomeMembro = "  JOAO  ", TipoContribuicao = TipoContribuicao.Oferta };
        var resultado = Assert.IsType<RelatorioContribuicaoViewModel>(Assert.IsType<ViewResult>(controller.Relatorio(filtro, consulta)).Model);
        Assert.Equal("JOAO", resultado.Filtro.NomeMembro);
        Assert.Equal(joao.Nome, Assert.Single(resultado.Lista).Membro?.Nome);
        Assert.Equal(30m, resultado.Total);

        filtro.NomeMembro = "  ";
        var semNome = Assert.IsType<RelatorioContribuicaoViewModel>(Assert.IsType<ViewResult>(controller.Relatorio(filtro, consulta)).Model);
        Assert.Null(semNome.Filtro.NomeMembro);
        Assert.Equal(50m, semNome.Total);
    }

    [Fact]
    public async Task MovimentoMostraTodosOsLancamentosVinculadosAoCaixa()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var membro = new Membro { Nome = "Membro" };
        var caixa = new Caixa { TipoContribuicao = TipoContribuicao.Oferta };
        var outroCaixa = new Caixa { TipoContribuicao = TipoContribuicao.Oferta };
        db.AddRange(membro, caixa, outroCaixa);
        await db.SaveChangesAsync();

        db.Contribuicao.AddRange(
            new Contribuicao { Membro = membro, CaixaID = caixa.Id, TipoContribuicao = TipoContribuicao.Oferta, FormaPagto = FormaPagto.Pix, DataPagamento = DateTime.Today, Valor = 30m },
            new Contribuicao { Membro = membro, CaixaID = caixa.Id, TipoContribuicao = TipoContribuicao.Dízimo, FormaPagto = FormaPagto.Dinheiro, DataPagamento = DateTime.Today.AddMonths(-2), Valor = 20m },
            new Contribuicao { Membro = membro, CaixaID = outroCaixa.Id, TipoContribuicao = TipoContribuicao.Oferta, DataPagamento = DateTime.Today, Valor = 90m });
        await db.SaveChangesAsync();

        var (_, _, caixas) = Servicos(db);
        var controller = new CaixaController(caixas);
        var movimento = Assert.IsType<RelatorioMovimentoCaixaViewModel>(Assert.IsType<ViewResult>(controller.Movimento(caixa.Id)).Model);
        Assert.Equal(TipoContribuicao.Oferta, movimento.Caixa.TipoContribuicao);
        Assert.Collection(movimento.Lista.OrderBy(item => item.Valor),
            item => { Assert.Equal(20m, item.Valor); Assert.Equal(FormaPagto.Dinheiro, item.FormaPagto); },
            item => { Assert.Equal(30m, item.Valor); Assert.Equal(FormaPagto.Pix, item.FormaPagto); });
        Assert.IsType<NotFoundResult>(controller.Movimento(0));
        Assert.IsType<NotFoundResult>(controller.ExportarPdf(0));
    }

    [Fact]
    public async Task ReciboDisponivelGeraPdfEReciboEstornadoRetorna404()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var contribuicao = await CriarDizimo(db);
        var (contribuicoes, _, _) = Servicos(db);
        var controller = new ContribuicaoController(contribuicoes, db, BancoTeste.Mapper, new AcessoTeste(1))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var pdf = Assert.IsType<FileContentResult>(await controller.ImprimirComprovante(contribuicao.Id));
        Assert.Equal("application/pdf", pdf.ContentType);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(pdf.FileContents, 0, 5));
        Assert.Equal($"Recibo-{contribuicao.Id}.pdf", pdf.FileDownloadName);

        var termico = Assert.IsType<FileContentResult>(await controller.ImprimirComprovante(contribuicao.Id, termico: true));
        Assert.Equal("application/pdf", termico.ContentType);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(termico.FileContents, 0, 5));
        Assert.Equal($"inline; filename=\"Recibo-{contribuicao.Id}-80mm.pdf\"", controller.Response.Headers.ContentDisposition.ToString());

        await contribuicoes.Estornar(contribuicao.Id, "Lançamento registrado em duplicidade");
        Assert.IsType<NotFoundResult>(await controller.ImprimirComprovante(contribuicao.Id));
        Assert.IsType<NotFoundResult>(await controller.ImprimirComprovante(contribuicao.Id, termico: true));
        Assert.IsType<NotFoundResult>(await controller.Comprovante(contribuicao.Id));
        Assert.IsType<NotFoundResult>(await controller.ImprimirComprovante(0));
    }

    [Fact]
    public async Task PainelSomaDizimosEOfertasEExibeMissoesZeradas()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        db.Caixa.AddRange(
            new Caixa { Id = 1, TipoContribuicao = TipoContribuicao.Missão, SaldoAtual = 25.75m },
            new Caixa { Id = 2, TipoContribuicao = TipoContribuicao.Missão, SaldoAtual = 10m, Cancelado = true },
            new Caixa { Id = 3, TipoContribuicao = TipoContribuicao.Dízimo, SaldoAtual = 50m },
            new Caixa { Id = 4, TipoContribuicao = TipoContribuicao.Oferta, SaldoAtual = 15.50m });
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
        var painel = Assert.IsType<DashboardViewModel>(view.Model);
        Assert.Equal(50m, painel.SaldoCaixaDizimo);
        Assert.Equal(15.50m, painel.SaldoCaixaOfertas);
        Assert.Equal(65.50m, painel.SaldoCaixaTotal);
        Assert.Equal(0m, painel.SaldoCaixaMissao);
        Assert.Equal(25.75m, await caixas.ObterSaldoAtualAsync(TipoContribuicao.Missão));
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
        Assert.Equal(hoje, despesa.DataVencimento);
        Assert.Equal(hoje, despesa.DataPagamento);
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
                DataExclusao, CaixaId, GeradaNoFechamento, DataVencimento, TipoRepeticao)
            VALUES (1, {fornecedor.Id}, 'Repasse histórico', {14.90m}, {hoje}, {(int)TipoContribuicao.Oferta}, {hoje}, 0, 1, {hoje}, 0)
            """);

        var (_, _, caixas) = Servicos(db);
        var movimento = Assert.Single(caixas.ObterRelatorio(Filtro(TipoContribuicao.Oferta)).Lista);
        Assert.Equal(-14.90m, movimento.Valor);
        Assert.Equal("Fornecedor indisponível", movimento.Origem);
        Assert.Null(movimento.FormaPagto);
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
