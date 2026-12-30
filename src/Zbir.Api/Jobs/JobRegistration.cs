using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;
using Zbir.Infrastructure;
using Zbir.Infrastructure.Jobs;

namespace Zbir.Api.Jobs;

internal static class JobRegistration
{
    public const string WakePath = "/wake";
    public const string KeyHeader = "X-Wake-Key";

    public static IServiceCollection AddDueJobs(this IServiceCollection services, string? monobankToken)
    {
        if (!string.IsNullOrWhiteSpace(monobankToken))
        {
            services.AddMonobank(monobankToken).AddMonobankImport();
        }

        return services
            .AddJobs()
            .AddSingleton<IHostedService>(provider => new DueJobRunner(
                provider.GetRequiredService<DueMessagesJob>(),
                provider.GetRequiredService<JobSignals>().Messages,
                provider.GetRequiredService<IHostApplicationLifetime>()))
            .AddSingleton<IHostedService>(provider => new DueJobRunner(
                provider.GetRequiredService<DuePaymentsJob>(),
                provider.GetRequiredService<JobSignals>().Payments,
                provider.GetRequiredService<IHostApplicationLifetime>()));
    }

    public static void MapWakeUp(this IEndpointRouteBuilder app, string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException("Telegram:UseWebhook requires Wake:Key.");
        }

        var expected = Hash(key);
        app.MapGet(WakePath, (HttpRequest request, JobSignals signals) =>
        {
            if (!CryptographicOperations.FixedTimeEquals(Hash($"{request.Headers[KeyHeader]}"), expected))
            {
                return Results.Unauthorized();
            }

            signals.Notify();

            return Results.Text("OK");
        }).AllowAnonymous();
    }

    public static RouteHandlerBuilder NotifiesJobs(this RouteHandlerBuilder endpoint) =>
        endpoint.AddEndpointFilter(async (context, next) =>
        {
            var result = await next(context);
            context.HttpContext.RequestServices.GetService<JobSignals>()?.Notify();

            return result;
        });

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
