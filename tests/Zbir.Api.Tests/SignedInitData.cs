using System.Security.Cryptography;
using System.Text;

namespace Zbir.Api.Tests;

internal static class SignedInitData
{
    public const string BotToken = "1:test-token";

    public static string Create(long telegramUserId, DateTimeOffset signedAt, string botToken = BotToken) =>
        Sign(
            new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["auth_date"] = $"{signedAt.ToUnixTimeSeconds()}",
                ["query_id"] = "test-query",
                ["user"] = $$"""{"id":{{telegramUserId}},"first_name":"Тест & Ко","language_code":"uk"}"""
            },
            botToken);

    public static string Sign(SortedDictionary<string, string> fields, string botToken = BotToken)
    {
        var secretKey = HMACSHA256.HashData("WebAppData"u8, Encoding.UTF8.GetBytes(botToken));
        var signedText = string.Join('\n', fields.Select(field => $"{field.Key}={field.Value}"));
        var hash = Convert.ToHexStringLower(HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(signedText)));
        var query = fields.Select(field => $"{field.Key}={Uri.EscapeDataString(field.Value)}");

        return $"{string.Join('&', query)}&hash={hash}";
    }
}
