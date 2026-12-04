using System.Security.Claims;
using CleverWeb.Features.Auth.Services;
using CleverWeb.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CleverWeb.Tests;

public class AutenticacaoTests
{
    private const string SenhaTeste = "senha exclusiva de teste 2026";

    [Fact]
    public void HashValidaSenhaEContinuaAceitandoFormatoAnterior()
    {
        var hash = AuthService.HashSenha(SenhaTeste);

        Assert.True(AuthService.VerificarSenha(SenhaTeste, hash));
        Assert.True(AuthService.VerificarSenha(SenhaTeste, hash.Replace(':', '.')));
        Assert.False(AuthService.VerificarSenha("senha incorreta", hash));
        Assert.NotEqual(hash, AuthService.HashSenha(SenhaTeste));
    }

    [Theory]
    [InlineData("")]
    [InlineData("sem-separador")]
    [InlineData("invalido:***")]
    public void HashInvalidoRecusaLogin(string hash)
    {
        Assert.False(AuthService.VerificarSenha(SenhaTeste, hash));
    }

    [Fact]
    public async Task BancoNovoSoRecebeAdministradorQuandoConfigurado()
    {
        using var banco = new BancoTeste(criarEsquema: false);
        await using var db = banco.Abrir();
        await db.Database.MigrateAsync();
        await AdministradorInicial.ConfigurarAsync(db, banco.Options, new ConfigurationBuilder().Build());
        Assert.Empty(await db.Usuario.IgnoreQueryFilters().ToListAsync());

        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["BootstrapAdmin:UserName"] = "admin-teste",
            ["BootstrapAdmin:Password"] = SenhaTeste
        }).Build();

        await AdministradorInicial.ConfigurarAsync(db, banco.Options, configuracao);
        await AdministradorInicial.ConfigurarAsync(db, banco.Options, configuracao);

        var administrador = Assert.Single(await db.Usuario.IgnoreQueryFilters().ToListAsync());
        Assert.True(administrador.IsGlobalAdmin);
        Assert.True(administrador.Ativo);
        var auth = new AuthService(db);
        Assert.NotNull(auth.Autenticar("admin-teste", SenhaTeste));
        Assert.Null(auth.Autenticar("admin-teste", SenhaTeste, tenantId: 2));
    }

    [Fact]
    public async Task AlterarSenhaRevogaSessaoAnterior()
    {
        using var banco = new BancoTeste();
        await using var db = banco.Abrir(1);
        var usuario = new Usuario { UserName = "conta-teste", PasswordHash = AuthService.HashSenha(SenhaTeste), Membro = new Membro { Nome = "Pessoa de teste" } };
        db.Add(usuario);
        await db.SaveChangesAsync();

        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
            new Claim("tenant_id", "1"),
            new Claim(AuthService.SessionVersionClaim, AuthService.VersaoSessao(usuario.PasswordHash))
        }, "Teste"));
        var auth = new AuthService(db);
        Assert.True(await auth.SessaoValida(principal));

        usuario.PasswordHash = AuthService.HashSenha("outra senha exclusiva de teste");
        await db.SaveChangesAsync();

        Assert.False(await auth.SessaoValida(principal));
    }
}
