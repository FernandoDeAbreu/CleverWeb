using AutoMapper;
using CleverWeb.Data;
using CleverWeb.Features.Caixa.Services;
using CleverWeb.Infrastructure.Tenant;
using CleverWeb.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CleverWeb.Tests;

internal sealed class BancoTeste : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:;Foreign Keys=True");

    public static IMapper Mapper { get; } = new MapperConfiguration(cfg => cfg.AddMaps(typeof(CaixaService).Assembly)).CreateMapper();
    public DbContextOptions<CleverDbContext> Options { get; }

    public BancoTeste(bool criarEsquema = true, params IInterceptor[] interceptors)
    {
        _connection.Open();
        Options = new DbContextOptionsBuilder<CleverDbContext>().UseSqlite(_connection)
            .AddInterceptors(interceptors).Options;

        if (criarEsquema)
        {
            using var db = Abrir();
            db.Database.EnsureCreated();
            db.Tenant.AddRange(
                new Tenant { Id = 1, Nome = "Igreja A", Slug = "default", Ativo = true },
                new Tenant { Id = 2, Nome = "Igreja B", Slug = "igreja-b", Ativo = true });
            db.SaveChanges();
        }
    }

    public CleverDbContext Abrir(int? tenantId = null, bool admin = false) => new(Options, new AcessoTeste(tenantId, admin));

    public void Dispose() => _connection.Dispose();
}

internal sealed record AcessoTeste(int? CurrentTenantId, bool IsGlobalAdmin = false) : ITenantAccessor;
