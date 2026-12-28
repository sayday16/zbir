using System.Text.Json.Serialization;

namespace Zbir.Infrastructure.Monobank;

internal sealed record ClientInfoResponse(IReadOnlyList<JarResponse>? Jars, string? WebHookUrl = null);

internal sealed record WebhookRequest([property: JsonPropertyName("webHookUrl")] string WebHookUrl);

internal sealed record WebhookResponse(WebhookDataResponse? Data);

internal sealed record WebhookDataResponse(string? Account, WebhookItemResponse? StatementItem);

internal sealed record WebhookItemResponse(long Amount);

internal sealed record JarResponse
{
    public required string Id { get; init; }

    public string? Title { get; init; }

    public string? SendId { get; init; }

    public required int CurrencyCode { get; init; }

    public required long Balance { get; init; }
}

internal sealed record StatementItemResponse
{
    public required string Id { get; init; }

    public required long Time { get; init; }

    public required long Amount { get; init; }

    public required int CurrencyCode { get; init; }

    public string? Description { get; init; }

    public string? Comment { get; init; }

    public bool Hold { get; init; }
}
