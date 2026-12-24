using Zbir.Domain.Games;

namespace Zbir.Domain.Groups;

public sealed class Group
{
    public const int NameMaxLength = 100;
    public const long DefaultGamePriceKopecks = 2000;
    public const int DefaultTeamCount = 3;

    public const int ConnectionCodeMaxLength = 64;

    public static readonly TimeSpan ConnectionCodeLifetime = TimeSpan.FromHours(1);

    private Group(Guid id, string name, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        CreatedAt = createdAt;
        GamePriceKopecks = DefaultGamePriceKopecks;
        CreditsFullNameMatch = true;
        Format = MatchFormat.Default;
        TeamCount = DefaultTeamCount;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public long GamePriceKopecks { get; private set; }

    public bool CreditsFullNameMatch { get; private set; }

    public MatchFormat Format { get; private set; }

    public int TeamCount { get; private set; }

    public long? TelegramChatId { get; private set; }

    public long? OrganizerTelegramId { get; private set; }

    public string? ConnectionCode { get; private set; }

    public DateTimeOffset? ConnectionCodeExpiresAt { get; private set; }

    public static Group Create(string name, DateTimeOffset createdAt) =>
        new(Guid.CreateVersion7(), RequiredName.Normalize(name, NameMaxLength), createdAt.ToUniversalTime());

    public void SetGamePrice(long kopecks)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(kopecks);
        GamePriceKopecks = kopecks;
    }

    public void SetGameFormat(MatchFormat format, int teamCount)
    {
        Game.EnsureSupportedTeamCount(teamCount);
        Format = format;
        TeamCount = teamCount;
    }

    public void IssueConnectionCode(string code, DateTimeOffset issuedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ConnectionCode = code;
        ConnectionCodeExpiresAt = issuedAt.ToUniversalTime() + ConnectionCodeLifetime;
    }

    public bool TryConnectChat(string code, long chatId, long organizerId, DateTimeOffset now)
    {
        if (ConnectionCode is null
            || !string.Equals(ConnectionCode, code, StringComparison.Ordinal)
            || now >= ConnectionCodeExpiresAt)
        {
            return false;
        }

        TelegramChatId = chatId;
        OrganizerTelegramId = organizerId;
        ConnectionCode = null;
        ConnectionCodeExpiresAt = null;

        return true;
    }

    public void MoveChat(long newChatId)
    {
        if (TelegramChatId is null)
        {
            throw new InvalidOperationException("Group chat is not connected.");
        }

        TelegramChatId = newChatId;
    }

    public void SetFullNameMatching(bool isEnabled) => CreditsFullNameMatch = isEnabled;
}
