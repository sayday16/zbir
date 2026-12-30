namespace Zbir.Infrastructure.Jobs;

public interface IDueJob
{
    Task<DateTimeOffset?> RunAsync(CancellationToken cancellationToken);
}
