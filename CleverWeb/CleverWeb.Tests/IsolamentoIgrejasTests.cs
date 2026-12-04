using CleverWeb.Features.Users.Services;
using CleverWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace CleverWeb.Tests;

public class IsolamentoIgrejasTests
{
    [Fact]
    public async Task MesmoModeloAplicaFiltroDaIgrejaDeCadaContexto()
    {
        using var banco = new BancoTeste();
        await using var igrejaA = banco.Abrir(1);
        await using var igrejaB = banco.Abrir(2);
        await using var semIgreja = banco.Abrir();
        igrejaA.Membro.Add(new Membro { Nome = "Membro A" });
        igrejaB.Membro.Add(new Membro { Nome = "Membro B" });
        await igrejaA.SaveChangesAsync();
        await igrejaB.SaveChangesAsync();

        Assert.Equal("Membro A", await igrejaA.Membro.Select(m => m.Nome).SingleAsync());
        Assert.Equal("Membro B", await igrejaB.Membro.Select(m => m.Nome).SingleAsync());
        Assert.Empty(await semIgreja.Membro.ToListAsync());
    }

    [Fact]
    public async Task EscritaRequerUmaIgreja()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir();
        db.Membro.Add(new Membro { Nome = "Membro sem igreja" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task AdministradorGlobalPodeCadastrarUsuarioNaIgrejaSelecionada()
    {
        using var banco = new BancoTeste();
        await using var igrejaB = banco.Abrir(2);
        var membro = new Membro { Nome = "Membro B" };
        igrejaB.Membro.Add(membro);
        await igrejaB.SaveChangesAsync();

        await using var dbAdmin = banco.Abrir(1, admin: true);
        var usuarios = new UserService(dbAdmin, new AcessoTeste(1, IsGlobalAdmin: true));
        usuarios.CriarUsuario("membro-b", "senha exclusiva de teste", tenantId: 2, membroId: membro.Id);

        var usuario = await igrejaB.Usuario.SingleAsync();
        Assert.Equal(2, usuario.TenantId);
        Assert.Equal(membro.Id, usuario.MembroId);
        Assert.Empty(await dbAdmin.Usuario.ToListAsync());
    }
}
