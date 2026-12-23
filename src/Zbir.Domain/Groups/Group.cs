namespace Zbir.Domain.Groups;

public sealed class Group
{
    public const int NameMaxLength = 100;
    public const long DefaultGamePriceKopecks = 2000;

    private Group(Guid id, string name, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        CreatedAt = createdAt;
        GamePriceKopecks = DefaultGamePriceKopecks;
        CreditsFullNameMatch = true;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public long GamePriceKopecks { get; private set; }

    public bool CreditsFullNameMatch { get; private set; }

    public static Group Create(string name, DateTimeOffset createdAt) =>
        new(Guid.CreateVersion7(), RequiredName.Normalize(name, NameMaxLength), createdAt.ToUniversalTime());

    public void SetGamePrice(long kopecks)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(kopecks);
        GamePriceKopecks = kopecks;
    }

    public void SetFullNameMatching(bool isEnabled) => CreditsFullNameMatch = isEnabled;
}
