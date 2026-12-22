using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zbir.Infrastructure.Persistence;

namespace Zbir.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'ConnectionStrings:Zbir' is not configured.");
        }

        return services.AddDbContext<ZbirDbContext>(options => options.UseNpgsql(connectionString));
    }
}
