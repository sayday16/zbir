using System.Buffers.Text;

namespace Zbir.Infrastructure.Telegram;

internal sealed record PaymentButton(
    PaymentAction Action,
    Guid TransactionId,
    string Version,
    Guid? MemberId = null)
{
    private const string Prefix = "pay:";
    private const int EncodedIdLength = 22;

    public static bool IsMatch(string? data) => data?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static PaymentButton? Parse(string? data)
    {
        if (data?.Split(':') is not ["pay", [var action], var version, var transaction, var member]
            || !Enum.IsDefined((PaymentAction)action)
            || DecodeId(transaction) is not { } transactionId)
        {
            return null;
        }

        return new PaymentButton((PaymentAction)action, transactionId, version, DecodeId(member));
    }

    public string Encode() =>
        $"{Prefix}{(char)Action}:{Version}:{EncodeId(TransactionId)}:{(MemberId is { } id ? EncodeId(id) : string.Empty)}";

    private static string EncodeId(Guid id) => Base64Url.EncodeToString(id.ToByteArray());

    private static Guid? DecodeId(string text) =>
        text.Length == EncodedIdLength && Base64Url.IsValid(text)
            ? new Guid(Base64Url.DecodeFromChars(text))
            : null;
}
