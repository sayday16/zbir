using Microsoft.AspNetCore.Authentication;
using Zbir.Infrastructure;

namespace Zbir.Api.MiniApp;

internal static class MiniAppRegistration
{
    public static IServiceCollection AddMiniApp(this IServiceCollection services, string? botToken)
    {
        services
            .AddSingleton(provider => new InitDataValidator(botToken, provider.GetRequiredService<TimeProvider>()))
            .AddGames()
            .AddProblemDetails()
            .AddAuthorization()
            .AddAuthentication(MiniAppAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, MiniAppAuthenticationHandler>(
                MiniAppAuthenticationHandler.SchemeName,
                configureOptions: null);

        return services;
    }
}
