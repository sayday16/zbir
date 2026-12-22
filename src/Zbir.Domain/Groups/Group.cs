namespace Zbir.Domain.Groups;

public sealed class Group
{
    public const int NameMaxLength = 100;

    private Group(Guid id, string name, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Group Create(string name, DateTimeOffset createdAt) =>
        new(Guid.CreateVersion7(), RequiredName.Normalize(name, NameMaxLength), createdAt.ToUniversalTime());
}
