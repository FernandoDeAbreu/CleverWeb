using CleverWeb.Data;
using CleverWeb.Features.Caixa.Services;
using CleverWeb.Features.Contribuicao.ViewModels;
using CleverWeb.Features.Despesa;
using CleverWeb.Features.Despesa.Services;
using CleverWeb.Features.Despesa.ViewModels;
using CleverWeb.Features.Shared;
using CleverWeb.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Tests;

public class DespesasPagasERecorrentesTests
{
    [Fact]
    public async Task ListaFiltraPeloMesDeVencimentoComPagamentoEPaginacao()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var (servico, _, fornecedor) = await PrepararAsync(db);
        var dezembro = new DateTime(2026, 12, 1);
        db.Despesa.AddRange(Enumerable.Range(1, 21).Select(numero => new Despesa
        {
            Descricao = $"Pendente {numero}",
            FornecedorId = fornecedor,
            Valor = 2.35m,
            DataVencimento = dezembro.AddDays(30).AddHours(23)
        }));
        db.Despesa.AddRange(
            new Despesa { Descricao = "Mês anterior", FornecedorId = fornecedor, Valor = 500m, DataVencimento = dezembro.AddTicks(-1) },
            new Despesa { Descricao = "Mês seguinte", FornecedorId = fornecedor, Valor = 500m, DataVencimento = dezembro.AddMonths(1) },
            new Despesa { Descricao = "Pagamento antecipado", FornecedorId = fornecedor, Valor = 75.20m, DataVencimento = dezembro, DataPagamento = dezembro.AddDays(-1) });
        await db.SaveChangesAsync();

        var controller = new DespesaController(servico, new RecorrenciaDespesaService(db), db, BancoTeste.Mapper)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var pendentes = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(
            await controller.Index("pendentes", pagina: 2, mes: "2026-12")).Model);
        Assert.Equal(DateOnly.FromDateTime(dezembro), pendentes.Periodo.Inicio);
        Assert.Equal(21, pendentes.TotalRegistros);
        Assert.Equal(2, pendentes.Pagina);
        Assert.Single(pendentes.Itens);
        Assert.Equal(49.35m, pendentes.ValorTotal);

        var pagas = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(
            await controller.Index("pagas", mes: "2026-12")).Model);
        Assert.Equal("Pagamento antecipado", Assert.Single(pagas.Itens).Descricao);
        Assert.Equal(75.20m, pagas.ValorTotal);

        var todas = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(
            await controller.Index(null, mes: "2026-12")).Model);
        Assert.Equal(124.55m, todas.ValorTotal);

        var mesAtual = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(await controller.Index(null)).Model);
        Assert.Equal(new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1), mesAtual.Periodo.Inicio);
        Assert.Null(mesAtual.Status);
        Assert.IsType<BadRequestObjectResult>(await controller.Index(null, mes: "2026-13"));
    }

    [Fact]
    public async Task ListaFiltraVencimentosPorDiaSemanaOuPeriodoPersonalizado()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var (servico, _, fornecedor) = await PrepararAsync(db);
        var segunda = new DateTime(2027, 1, 4);
        db.Despesa.AddRange(
            new Despesa { Descricao = "Fim da semana anterior", FornecedorId = fornecedor, Valor = 500m, DataVencimento = segunda.AddTicks(-1) },
            new Despesa { Descricao = "Segunda", FornecedorId = fornecedor, Valor = 12m, DataVencimento = segunda },
            new Despesa { Descricao = "Domingo", FornecedorId = fornecedor, Valor = 8m, DataVencimento = segunda.AddDays(6).AddHours(23) },
            new Despesa { Descricao = "Semana seguinte", FornecedorId = fornecedor, Valor = 30m, DataVencimento = segunda.AddDays(7) });
        await db.SaveChangesAsync();

        var controller = new DespesaController(servico, new RecorrenciaDespesaService(db), db, BancoTeste.Mapper)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var dia = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(await controller.Index(null,
            periodo: IntervaloPeriodo.Diario, data: new DateOnly(2027, 1, 4))).Model);
        Assert.Equal(12m, dia.ValorTotal);

        var semana = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(await controller.Index(null,
            periodo: IntervaloPeriodo.Semanal, data: new DateOnly(2027, 1, 7))).Model);
        Assert.Equal(20m, semana.ValorTotal);
        Assert.Equal(new DateOnly(2027, 1, 4), semana.Periodo.Inicio);
        Assert.Equal(new DateOnly(2027, 1, 11), semana.Periodo.Deslocar(1)?.Inicio);

        var personalizado = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(await controller.Index(null,
            periodo: IntervaloPeriodo.Personalizado, inicio: new DateOnly(2027, 1, 10), fim: new DateOnly(2027, 1, 11))).Model);
        Assert.Equal(38m, personalizado.ValorTotal);
        Assert.IsType<BadRequestObjectResult>(await controller.Index(null, periodo: IntervaloPeriodo.Personalizado,
            inicio: new DateOnly(2027, 1, 11), fim: new DateOnly(2027, 1, 10)));
    }

    [Fact]
    public async Task SomenteDespesaPagaImpactaSaldoMesmoAntesDoPrimeiroFechamento()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var (servico, caixa, fornecedor) = await PrepararAsync(db);
        db.Contribuicao.Add(new Contribuicao
        {
            Membro = new Membro { Nome = "Membro" },
            Valor = 80m,
            TipoContribuicao = TipoContribuicao.Oferta,
            DataPagamento = DateTime.Today
        });
        await db.SaveChangesAsync();

        var input = Lancamento(fornecedor, 25m);
        input.DataVencimento = DateTime.Today.AddMonths(1);
        Assert.True(await servico.Create(input));
        var despesa = await db.Despesa.SingleAsync();
        Assert.Equal(80m, await caixa.ObterSaldoAtualAsync(TipoContribuicao.Oferta));
        Assert.DoesNotContain(caixa.ObterRelatorio(FiltroDeHoje()).Lista, m => m.Tipo == "Saída");

        await servico.AtualizarPagamentoAsync(despesa.Id, true, DateTime.Today.AddHours(18));
        await servico.AtualizarPagamentoAsync(despesa.Id, true, DateTime.Today);
        Assert.Equal(55m, await caixa.ObterSaldoAtualAsync(TipoContribuicao.Oferta));
        Assert.Equal(DateTime.Today, Assert.Single(caixa.ObterRelatorio(FiltroDeHoje()).Lista, m => m.Tipo == "Saída").Data);

        await servico.AtualizarPagamentoAsync(despesa.Id, false, null);
        Assert.Null(despesa.DataPagamento);
        Assert.Equal(80m, await caixa.ObterSaldoAtualAsync(TipoContribuicao.Oferta));
    }

    [Fact]
    public async Task ParcelamentoDistribuiCentavosEApenasPrimeiraParcelaPodeNascerPaga()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var (servico, caixa, fornecedor) = await PrepararAsync(db, saldoInicial: 1000m);
        var model = Lancamento(fornecedor, 1000m, TipoRepeticaoDespesa.Parcelada);
        model.DataVencimento = new DateTime(2028, 1, 31);
        model.QuantidadeParcelas = 3;
        model.Paga = true;

        Assert.True(await servico.Create(model));
        Assert.True(await servico.Create(model));

        var parcelas = await db.Despesa.OrderBy(d => d.NumeroParcela).ToListAsync();
        Assert.Equal(new[] { 333.33m, 333.33m, 333.34m }, parcelas.Select(d => d.Valor));
        Assert.Equal(new[] { new DateTime(2028, 1, 31), new DateTime(2028, 2, 29), new DateTime(2028, 3, 31) }, parcelas.Select(d => d.DataVencimento));
        Assert.Equal(new int?[] { 1, 2, 3 }, parcelas.Select(d => d.NumeroParcela));
        Assert.Equal(1, Assert.Single(parcelas, d => d.DataPagamento.HasValue).NumeroParcela);
        Assert.Equal(666.67m, await caixa.ObterSaldoAtualAsync(TipoContribuicao.Oferta));
    }

    [Fact]
    public async Task EdicaoAjustaDiferencaEBloqueiaMudancasEnquantoDespesaEstiverFechada()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var (servico, caixa, fornecedor) = await PrepararAsync(db, saldoInicial: 200m);
        var model = Lancamento(fornecedor, 100m);
        model.Paga = true;
        Assert.True(await servico.Create(model));
        var despesa = await db.Despesa.SingleAsync();
        model.Valor = 120m;

        Assert.True(await servico.EditarAsync(despesa.Id, model));
        Assert.Equal(80m, await caixa.ObterSaldoAtualAsync(TipoContribuicao.Oferta));
        Assert.True(await servico.Create(Lancamento(fornecedor, 30m)));
        await caixa.FecharCaixa(FiltroDeHoje(), usuarioId: 1);
        Assert.True(despesa.CaixaId > 0);
        Assert.Equal(0, await db.Despesa.Where(d => d.DataPagamento == null).Select(d => d.CaixaId).SingleAsync());
        Assert.Equal(80m, await caixa.ObterSaldoAtualAsync(TipoContribuicao.Oferta));
        await Assert.ThrowsAsync<InvalidOperationException>(() => servico.EditarAsync(despesa.Id, model));
        await Assert.ThrowsAsync<InvalidOperationException>(() => servico.AtualizarPagamentoAsync(despesa.Id, false, null));

        var outraPaga = Lancamento(fornecedor, 15m);
        outraPaga.Paga = true;
        Assert.True(await servico.Create(outraPaga));
        await caixa.CancelarFechamento(despesa.CaixaId, "Cancelado para conferir o lançamento", usuarioId: 1);
        Assert.Equal(0, despesa.CaixaId);
        Assert.NotNull(despesa.DataPagamento);
        Assert.Equal(65m, await caixa.ObterSaldoAtualAsync(TipoContribuicao.Oferta));
        await servico.AtualizarPagamentoAsync(despesa.Id, false, null);
        Assert.Equal(185m, await caixa.ObterSaldoAtualAsync(TipoContribuicao.Oferta));
    }

    [Fact]
    public async Task RecorrenciaMensalPreservaDiaOriginalEReenvioNaoDuplicaMeses()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var (servico, caixa, fornecedor) = await PrepararAsync(db);
        var model = Lancamento(fornecedor, 50m, TipoRepeticaoDespesa.Fixa);
        model.DataVencimento = new DateTime(2028, 1, 31);
        var recorrencia = new RecorrenciaDespesaService(db);

        Assert.True(await servico.Create(model));
        Assert.True(await servico.Create(model));
        await recorrencia.GerarVencidasAsync(new DateTime(2028, 4, 30));
        await recorrencia.GerarVencidasAsync(new DateTime(2028, 4, 30));

        var ocorrencias = await db.Despesa.OrderBy(d => d.DataVencimento).ToListAsync();
        Assert.Equal(new[] { 31, 29, 31, 30 }, ocorrencias.Select(d => d.DataVencimento.Day));
        var serie = await db.RecorrenciaDespesa.SingleAsync();
        Assert.All(ocorrencias, d => { Assert.Equal(serie.Id, d.RecorrenciaId); Assert.Null(d.DataPagamento); });
        Assert.Equal(0m, await caixa.ObterSaldoAtualAsync(TipoContribuicao.Oferta));
    }

    [Fact]
    public async Task ListaMostraDespesasFixasFuturasComoPendentesSemGerarLancamentos()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var (servico, caixa, fornecedor) = await PrepararAsync(db);
        var hoje = DateTime.Today;
        var primeiro = new DateTime(hoje.Year, hoje.Month, 15).AddMonths(1);
        var despesa = Lancamento(fornecedor, 50m, TipoRepeticaoDespesa.Fixa);
        despesa.DataVencimento = primeiro;
        Assert.True(await servico.Create(despesa));
        var serie = await db.RecorrenciaDespesa.SingleAsync();
        var recorrencias = new RecorrenciaDespesaService(db);
        var controller = new DespesaController(servico, recorrencias, db, BancoTeste.Mapper)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var mesSeguinte = primeiro.AddMonths(1).ToString("yyyy-MM");

        var pendentes = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(
            await controller.Index("pendentes", mes: mesSeguinte)).Model);
        var prevista = Assert.Single(pendentes.Itens);
        Assert.True(prevista.Prevista);
        Assert.False(prevista.Paga);
        Assert.Equal(serie.Id, prevista.RecorrenciaId);
        Assert.Equal(primeiro.AddMonths(1), prevista.DataVencimento);
        Assert.Equal(50m, pendentes.ValorTotal);

        var pagas = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(
            await controller.Index("pagas", mes: mesSeguinte)).Model);
        Assert.Empty(pagas.Itens);
        Assert.Equal(0m, pagas.ValorTotal);
        Assert.Equal(0m, await caixa.ObterSaldoAtualAsync(TipoContribuicao.Oferta));
        Assert.Equal(1, await db.Despesa.CountAsync());

        var futuro = DateOnly.FromDateTime(primeiro.AddMonths(2));
        var intervalo = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(await controller.Index(null,
            periodo: IntervaloPeriodo.Personalizado, inicio: futuro, fim: futuro.AddMonths(2))).Model);
        Assert.Equal(3, intervalo.TotalRegistros);
        Assert.Equal(150m, intervalo.ValorTotal);

        await recorrencias.GerarVencidasAsync(primeiro.AddMonths(1));
        var gerada = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(
            await controller.Index(null, mes: mesSeguinte)).Model);
        Assert.False(Assert.Single(gerada.Itens).Prevista);

        await recorrencias.EncerrarAsync(serie.Id);
        var encerrada = Assert.IsType<ListaDespesasViewModel>(Assert.IsType<ViewResult>(
            await controller.Index(null, mes: futuro.ToString("yyyy-MM"))).Model);
        Assert.Empty(encerrada.Itens);
        Assert.Equal(2, await db.Despesa.CountAsync());
    }

    [Fact]
    public async Task EdicaoDaFixaValeParaProximaGeracaoEEncerramentoMantemOcorrencias()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var (servico, _, fornecedor) = await PrepararAsync(db);
        var primeiro = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 15).AddMonths(1);
        var model = Lancamento(fornecedor, 50m, TipoRepeticaoDespesa.Fixa);
        model.DataVencimento = primeiro;
        Assert.True(await servico.Create(model));
        var serie = await db.RecorrenciaDespesa.SingleAsync();
        var recorrencia = new RecorrenciaDespesaService(db);

        await recorrencia.AtualizarAsync(new RecorrenciaDespesaViewModel
        {
            Id = serie.Id,
            Descricao = "Novo valor da mensalidade",
            CaixaSaida = TipoContribuicao.Oferta,
            FornecedorId = fornecedor,
            Valor = 65m,
            DiaVencimento = 20
        });
        await recorrencia.GerarVencidasAsync(primeiro.AddMonths(1).AddDays(5));
        await recorrencia.EncerrarAsync(serie.Id);
        await recorrencia.GerarVencidasAsync(primeiro.AddMonths(3));

        var despesas = await db.Despesa.OrderBy(d => d.DataVencimento).ToListAsync();
        Assert.Equal(new[] { 50m, 65m }, despesas.Select(d => d.Valor));
        Assert.Equal(new[] { 15, 20 }, despesas.Select(d => d.DataVencimento.Day));
        Assert.Null(serie.ProximoVencimento);
    }

    [Fact]
    public async Task MigracaoPreservaPagamentoValorVinculoESaldoDoCaixa()
    {
        using var banco = new BancoTeste(criarEsquema: false);
        await using var db = banco.Abrir(1);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261204112127_IdentificarSolicitacoesFinanceiras");
        var fornecedor = await db.Fornecedor.OrderBy(f => f.Id).Select(f => f.Id).FirstAsync();
        var caixa = new Caixa { TipoContribuicao = TipoContribuicao.Oferta, SaldoAtual = 76m };
        db.Caixa.Add(caixa);
        await db.SaveChangesAsync();
        var data = new DateTime(2026, 4, 20, 16, 45, 0);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Despesa (TenantId, FornecedorId, Descricao, Valor, DataPagamento, CaixaSaida,
                DataExclusao, CaixaId, GeradaNoFechamento)
            VALUES (1, {fornecedor}, 'Pagamento anterior', {24m}, {data}, {(int)TipoContribuicao.Oferta}, {DateTime.MinValue}, {caixa.Id}, 0)
            """);

        await migrator.MigrateAsync();

        var despesa = await db.DespesasPagas.SingleAsync(d => d.Descricao == "Pagamento anterior");
        Assert.Equal(data, despesa.DataPagamento);
        Assert.Equal(data.Date, despesa.DataVencimento.Date);
        Assert.Equal(caixa.Id, despesa.CaixaId);
        Assert.Equal(24m, despesa.Valor);
        Assert.Equal(76m, await db.Caixa.Where(c => c.Id == caixa.Id).Select(c => c.SaldoAtual).SingleAsync());
    }

    private static FiltroMovimentoCaixaViewModel FiltroDeHoje() => new()
    {
        TipoContribuicao = TipoContribuicao.Oferta,
        DataInicio = DateTime.Today,
        DataFim = DateTime.Today
    };

    private static DespesaViewModel Lancamento(int fornecedorId, decimal valor, TipoRepeticaoDespesa tipo = TipoRepeticaoDespesa.Única) => new()
    {
        Descricao = "Material de escritório",
        Valor = valor,
        FornecedorId = fornecedorId,
        DataVencimento = DateTime.Today,
        TipoRepeticao = tipo,
        CaixaSaida = TipoContribuicao.Oferta,
        SolicitacaoId = Guid.NewGuid()
    };

    private static async Task<(DespesaService, CaixaService, int)> PrepararAsync(CleverDbContext db, decimal? saldoInicial = null)
    {
        var fornecedor = new Fornecedor { Descricao = "Fornecedor" };
        db.Fornecedor.Add(fornecedor);
        if (saldoInicial is { } saldo)
            db.Caixa.Add(new Caixa { TipoContribuicao = TipoContribuicao.Oferta, SaldoAtual = saldo });
        await db.SaveChangesAsync();

        var acesso = new AcessoTeste(1);
        var caixa = new CaixaService(db, BancoTeste.Mapper, acesso);
        return (new DespesaService(db, acesso, caixa), caixa, fornecedor.Id);
    }
}
