using System.Text;

namespace Zbir.Domain.Payments;

public static class PayerSignature
{
    private const string SenderPrefix = "від:";
    private const string OwnerCard = "з чорної картки";

    public static string? Normalize(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var text = description.Normalize(NormalizationForm.FormC).ToLowerInvariant().Trim();

        if (text.StartsWith(SenderPrefix, StringComparison.Ordinal))
        {
            text = text[SenderPrefix.Length..];
        }

        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        return words.Length == 0 ? null : string.Join(' ', words);
    }

    public static bool IsOwnerCard(string? signature) => signature == OwnerCard;

    public static bool CanBeRemembered(string? signature) => signature is not null && !IsOwnerCard(signature);
}
