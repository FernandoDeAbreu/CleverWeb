using CleverWeb.Data;
using CleverWeb.Infrastructure.Tenant;
using CleverWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace CleverWeb.Features.Auth.Services;

public static class AdministradorInicial
{
    public static async Task ConfigurarAsync(CleverDbContext consulta, DbContextOptions<CleverDbContext> options, IConfiguration configuration)
    {
        var usuario = configuration["BootstrapAdmin:UserName"]?.Trim();
        var senha = configuration["BootstrapAdmin:Password"];
        if (usuario is null && senha is null)
            return;

        if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrWhiteSpace(senha)
            || senha.Length < 16 || AuthService.SenhaAdministrativaPublicada(senha))
            throw new InvalidOperationException("Configure um usuário e uma senha inédita de pelo menos 16 caracteres para o administrador inicial.");

        var slug = configuration["BootstrapAdmin:TenantSlug"]?.Trim() ?? "default";
        var tenantId = await consulta.Tenant.Where(t => t.Slug == slug && t.Ativo).Select(t => t.Id).SingleOrDefaultAsync();
        if (tenantId == 0)
            throw new InvalidOperationException("A igreja do administrador inicial não existe ou está inativa.");

        await using var db = new CleverDbContext(options, new AcessoInicial(tenantId));
        await using var transaction = await db.Database.BeginTransactionAsync();
        var existente = await db.Usuario.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(u => u.UserName == usuario);
        if (existente != null)
        {
            if (existente.TenantId != tenantId || !existente.IsGlobalAdmin || !existente.Ativo
                || !AuthService.VerificarSenha(senha, existente.PasswordHash))
                throw new InvalidOperationException("O nome configurado para o administrador inicial já está em uso. Use um nome novo ou remova a configuração de provisionamento.");

            return;
        }

        var membro = new Models.Membro
        {
            TenantId = tenantId,
            Nome = "Administrador",
            DataCadastro = DateTime.UtcNow
        };
        db.Usuario.Add(new Usuario
        {
            TenantId = tenantId,
            Membro = membro,
            UserName = usuario,
            PasswordHash = AuthService.HashSenha(senha),
            Ativo = true,
            IsGlobalAdmin = true
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private sealed record AcessoInicial(int? CurrentTenantId) : ITenantAccessor;
}
