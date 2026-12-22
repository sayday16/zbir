using Microsoft.Extensions.Diagnostics.HealthChecks;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Api;

public sealed class DatabaseHealthCheck(ZbirDbContext dbContext) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default) =>
        await dbContext.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Database is unavailable.");
}
