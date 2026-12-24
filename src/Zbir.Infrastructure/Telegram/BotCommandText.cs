namespace Zbir.Infrastructure.Telegram;

public sealed record BotCommandText(string Name, string Argument)
{
    public static BotCommandText? Parse(string? text, string botUsername)
    {
        if (text is null || !text.StartsWith('/'))
        {
            return null;
        }

        var parts = text[1..].Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length == 0)
        {
            return null;
        }

        var address = parts[0].Split('@', 2);
        var isForThisBot = address.Length == 1
            || address[1].Equals(botUsername, StringComparison.OrdinalIgnoreCase);

        return isForThisBot
            ? new BotCommandText(address[0].ToLowerInvariant(), parts.ElementAtOrDefault(1) ?? string.Empty)
            : null;
    }
}
