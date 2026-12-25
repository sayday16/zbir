namespace Zbir.Infrastructure.Monobank;

internal sealed record ClientInfoResponse(IReadOnlyList<JarResponse>? Jars);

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
