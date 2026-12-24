using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace Zbir.Api.MiniApp;

public sealed class InitDataValidator(string? botToken, TimeProvider timeProvider)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private readonly byte[]? _secretKey = string.IsNullOrWhiteSpace(botToken)
        ? null
        : HMACSHA256.HashData("WebAppData"u8, Encoding.UTF8.GetBytes(botToken));

    public bool IsConfigured => _secretKey is not null;

    public long? FindTelegramUserId(string initData)
    {
        var fields = QueryHelpers.ParseQuery(initData);

        if (_secretKey is null
            || fields.Values.Any(values => values.Count != 1)
            || !fields.Remove("hash", out var hash)
            || !IsSigned(fields.Select(field => $"{field.Key}={field.Value}"), hash.ToString())
            || !IsFresh(fields.GetValueOrDefault("auth_date").ToString()))
        {
            return null;
        }

        return ReadUserId(fields.GetValueOrDefault("user").ToString());
    }

    private bool IsSigned(IEnumerable<string> fields, string hash)
    {
        var signedText = string.Join('\n', fields.Order(StringComparer.Ordinal));
        var expectedHash = Convert.ToHexStringLower(
            HMACSHA256.HashData(_secretKey!, Encoding.UTF8.GetBytes(signedText)));

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expectedHash),
            Encoding.UTF8.GetBytes(hash));
    }

    private bool IsFresh(string authDate) =>
        long.TryParse(authDate, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
        && timeProvider.GetUtcNow().ToUnixTimeSeconds() - seconds <= Lifetime.TotalSeconds;

    private static long? ReadUserId(string userJson)
    {
        if (userJson.Length == 0)
        {
            return null;
        }

        using var user = JsonDocument.Parse(userJson);

        return user.RootElement.GetProperty("id").GetInt64();
    }
}
