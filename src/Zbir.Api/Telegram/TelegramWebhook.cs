using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Types;
using Zbir.Infrastructure;
using Zbir.Infrastructure.Jobs;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Api.Telegram;

internal static class TelegramWebhook
{
    public static IServiceCollection AddTelegramWebhook(
        this IServiceCollection services,
        string? botToken,
        string? siteAddress)
    {
        if (string.IsNullOrWhiteSpace(botToken))
        {
            throw new InvalidOperationException("Telegram:UseWebhook requires Telegram:Token.");
        }

        if (!Uri.TryCreate(siteAddress, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("Telegram:UseWebhook requires an HTTPS address in MiniApp:Url.");
        }

        return services
            .AddTelegramServices()
            .AddSingleton(new WebhookSecret(botToken))
            .AddHostedService(provider => ActivatorUtilities.CreateInstance<TelegramWebhookSetup>(provider, address));
    }

    public static void MapTelegramWebhook(this IEndpointRouteBuilder app) =>
        app.MapPost(BotSetup.WebhookPath, ReceiveAsync).AllowAnonymous();

    private static async Task<IResult> ReceiveAsync(
        HttpContext context,
        WebhookSecret secret,
        TelegramUpdateReceiver receiver,
        JobSignals signals,
        IHostApplicationLifetime lifetime,
        ILogger<TelegramUpdateReceiver> logger)
    {
        if (!secret.IsValid(context.Request.Headers[WebhookSecret.HeaderName]))
        {
            return Results.Unauthorized();
        }

        try
        {
            var update = await JsonSerializer.DeserializeAsync<Update>(
                context.Request.Body,
                JsonBotAPI.Options,
                context.RequestAborted);

            if (update is not null)
            {
                await receiver.ReceiveAsync(update, lifetime.ApplicationStopping);
                signals.Notify();
            }

            return Results.Ok();
        }
        catch (JsonException exception)
        {
            logger.LogError("An unreadable update is skipped: {Reason}", exception.Message);
            return Results.Ok();
        }
        catch (Exception exception) when (DatabaseFailure.IsTemporary(exception))
        {
            logger.LogWarning("The database is unavailable, Telegram will send the update again");
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
