using System.Text;
using CleverWeb.Features.Membro.Services;
using CleverWeb.Features.Membro.Validators;
using CleverWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace CleverWeb.Tests;

public class ImportacaoMembrosTests
{
    [Fact]
    public async Task CsvImportaQuinhentosMembrosNaCongregacaoSelecionadaUmaUnicaVez()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1, admin: true);
        var importacao = new ImportacaoMembrosService(db, new AcessoTeste(1, IsGlobalAdmin: true), new MembroValidator());
        var linhas = Enumerable.Range(1, 500).Select(numero => $"Membro com nome completo de teste {numero};20/01/1990;");
        using var csv = Csv("Nome completo;Data de nascimento;Telefone\n" + string.Join('\n', linhas));

        var previa = await importacao.AnalisarAsync(2, csv, default);
        Assert.Equal(500, previa.Novos.Count);
        Assert.Empty(previa.Pendencias);
        Assert.Empty(await db.Membro.IgnoreQueryFilters().ToListAsync());

        Assert.True(await importacao.ConfirmarAsync(2, previa.Novos, default));
        Assert.False(await importacao.ConfirmarAsync(2, previa.Novos, default));
        Assert.Empty(await db.Membro.ToListAsync());
        Assert.Equal(500, await db.Membro.IgnoreQueryFilters().CountAsync(membro => membro.TenantId == 2));
    }

    [Fact]
    public async Task PreviaSeparaPendenciasEConfereDuplicidadesApenasNaCongregacaoDeDestino()
    {
        using var banco = new BancoTeste();
        var nascimento = new DateTime(1990, 1, 20);
        await using var igrejaA = banco.Abrir(1);
        igrejaA.Membro.Add(new Membro { Nome = "Ana da Silva", DataNascimento = nascimento });
        await igrejaA.SaveChangesAsync();
        await using var igrejaB = banco.Abrir(2);
        igrejaB.Membro.Add(new Membro { Nome = "João Vítor", DataNascimento = nascimento });
        await igrejaB.SaveChangesAsync();
        await using var db = banco.Abrir(1, admin: true);
        var importacao = new ImportacaoMembrosService(db, new AcessoTeste(1, IsGlobalAdmin: true), new MembroValidator());
        using var csv = Csv("""
            Nome,Data de nascimento,Telefone
            ANA DA SILVA,1990-01-20,
            joao vitor,20/01/1990,
            Maria,1990-01-20,
            Maria,1990-01-20,999
            Elisa,,
            "Paula, da Silva",1990-01-21,
            """);

        var previa = await importacao.AnalisarAsync(2, csv, default);

        Assert.Equal(new[] { "ANA DA SILVA", "Paula, da Silva" }, previa.Novos.Select(item => item.Nome));
        Assert.Equal(new[] { 3, 4, 5, 6 }, previa.Pendencias.Select(item => item.Linha));
        Assert.False(await importacao.ConfirmarAsync(1, previa.Novos, default));
        Assert.Single(await db.Membro.ToListAsync());
    }

    private static MemoryStream Csv(string conteudo) => new(Encoding.UTF8.GetBytes(conteudo));
}
