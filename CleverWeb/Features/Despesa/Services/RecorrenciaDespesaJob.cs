using CleverWeb.Data;
using CleverWeb.Infrastructure.Tenant;
using Microsoft.EntityFrameworkCore;

namespace CleverWeb.Features.Despesa.Services;

public class RecorrenciaDespesaJob(IServiceScopeFactory scopeFactory, ILogger<RecorrenciaDespesaJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await GerarDespesasAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Falha ao buscar igrejas para gerar despesas fixas.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task GerarDespesasAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var consulta = scope.ServiceProvider.GetRequiredService<CleverDbContext>();
        var options = scope.ServiceProvider.GetRequiredService<DbContextOptions<CleverDbContext>>();
        var hoje = DateTime.Today;
        var igrejas = await consulta.Tenant.Where(t => t.Ativo).Select(t => t.Id).ToListAsync(cancellationToken);
        foreach (var igreja in igrejas)
        {
            try
            {
                await using var db = new CleverDbContext(options, new IgrejaDaRecorrencia(igreja));
                await new RecorrenciaDespesaService(db).GerarVencidasAsync(hoje, cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Falha ao gerar despesas fixas da igreja {IgrejaId}.", igreja);
            }
        }
    }

    private sealed record IgrejaDaRecorrencia(int? CurrentTenantId) : ITenantAccessor;
}
