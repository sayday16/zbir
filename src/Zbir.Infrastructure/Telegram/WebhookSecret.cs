using System.Security.Cryptography;
using System.Text;

namespace Zbir.Infrastructure.Telegram;

public sealed class WebhookSecret(string botToken)
{
    public const string HeaderName = "X-Telegram-Bot-Api-Secret-Token";

    private static readonly byte[] Purpose = "zbir-telegram-webhook"u8.ToArray();

    public string Value { get; } =
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(botToken), Purpose));

    public bool IsValid(string? candidate) =>
        candidate is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(candidate), Encoding.UTF8.GetBytes(Value));
}
