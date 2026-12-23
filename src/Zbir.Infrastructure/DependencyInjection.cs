using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Zbir.Infrastructure.Monobank;
using Zbir.Infrastructure.Payments;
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

        services.TryAddSingleton(TimeProvider.System);

        return services
            .AddDbContext<ZbirDbContext>(options => options.UseNpgsql(connectionString))
            .AddScoped<AttendanceService>()
            .AddScoped<PaymentService>();
    }

    public static IServiceCollection AddMonobankImport(this IServiceCollection services) =>
        services
            .AddTransient<IStatementSource, MonobankStatementSource>()
            .AddScoped<StatementImporter>();

    public static IServiceCollection AddMonobank(this IServiceCollection services, string? token)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<MonobankRequestGate>();
        services.Configure<MonobankOptions>(options => options.Token = token);
        services
            .AddHttpClient<MonobankClient>(client =>
            {
                client.BaseAddress = new Uri("https://api.monobank.ua/");
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();

        return services;
    }
}
