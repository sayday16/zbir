using Zbir.Infrastructure.Persistence;

namespace Zbir.Worker;

public sealed class DatabaseConnectionCheck(
    IServiceScopeFactory scopeFactory,
    ILogger<DatabaseConnectionCheck> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ZbirDbContext>();

        if (await dbContext.Database.CanConnectAsync(stoppingToken))
        {
            logger.LogInformation("Worker connected to the database");
        }
        else
        {
            logger.LogError("Worker cannot connect to the database");
        }
    }
}
