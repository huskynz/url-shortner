using Microsoft.EntityFrameworkCore;
using UrlShortener.Shared.Data;
using UrlShortener.Shared.Models;
using UrlShortener.Shared.Services;

namespace UrlShortener.Api;

public sealed class ApiV1Worker(IServiceScopeFactory scopes, ILogger<ApiV1Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
                await using var db = await factory.CreateDbContextAsync(stoppingToken);
                var cutoff = DateTimeOffset.UtcNow.AddMinutes(-10);
                var expired = await db.ApiIdempotency.Where(r => r.Actor == PublicTraffic.Actor && r.CreatedAt < cutoff)
                    .OrderBy(r => r.CreatedAt).Select(r => r.Key).Take(1000).ToListAsync(stoppingToken);
                if (expired.Count != 0)
                    await db.ApiIdempotency.Where(r => r.Actor == PublicTraffic.Actor && r.CreatedAt < cutoff && expired.Contains(r.Key))
                        .ExecuteDeleteAsync(stoppingToken);
                await scope.ServiceProvider.GetRequiredService<ApiV1Schedules>().ProcessDue(stoppingToken);
                await scope.ServiceProvider.GetRequiredService<ApiV1Operations>().Process(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                // Failed transactions remain pending and are retryable. No secrets
                // or database connection details enter the worker log.
                logger.LogWarning("API work rolled back ({ExceptionType}); will retry.", ex.GetType().Name);
            }
        }
    }
}
