namespace Zbir.Domain.Groups;

internal static class RequiredName
{
    public static string Normalize(string value, int maxLength)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        var trimmed = value.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, maxLength, nameof(value));

        return trimmed;
    }
}
