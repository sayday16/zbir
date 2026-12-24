using System.Text.Json;
using System.Text.Json.Serialization;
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
            .AddExceptionHandler<GameExceptionHandler>()
            .Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false)
            .ConfigureHttpJsonOptions(options =>
            {
                options.SerializerOptions.Converters.Add(
                    new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
                options.SerializerOptions.AllowOutOfOrderMetadataProperties = true;
                options.SerializerOptions.RespectNullableAnnotations = true;
                options.SerializerOptions.RespectRequiredConstructorParameters = true;
            })
            .AddAuthorization()
            .AddAuthentication(MiniAppAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, MiniAppAuthenticationHandler>(
                MiniAppAuthenticationHandler.SchemeName,
                configureOptions: null);

        return string.IsNullOrWhiteSpace(botToken) ? services : services.AddTelegramClient(botToken);
    }
}
