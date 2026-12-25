using Zbir.Domain.Groups;

namespace Zbir.Domain.Payments;

public sealed class JarConnection
{
    public const int PaymentUrlMaxLength = 200;

    public static readonly TimeSpan ImportOverlap = TimeSpan.FromDays(3);

    private JarConnection(Guid groupId, string jarId, Guid ownerId, DateTimeOffset countsFrom)
    {
        GroupId = groupId;
        JarId = jarId;
        OwnerId = ownerId;
        CountsFrom = countsFrom;
    }

    public Guid GroupId { get; private set; }

    public string JarId { get; private set; }

    public Guid OwnerId { get; private set; }

    public DateTimeOffset CountsFrom { get; private set; }

    public DateTimeOffset? ImportedThrough { get; private set; }

    public DateTimeOffset? LastImportedAt { get; private set; }

    public string? PaymentUrl { get; private set; }

    public static JarConnection Create(string jarId, Member owner, DateTimeOffset countsFrom)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jarId);

        return new JarConnection(owner.GroupId, jarId.Trim(), owner.Id, countsFrom.ToUniversalTime());
    }

    public void SetPaymentUrl(string? url) => PaymentUrl = url;

    public DateTimeOffset GetImportStart()
    {
        var nextStart = ImportedThrough - ImportOverlap;

        return nextStart > CountsFrom ? nextStart.Value : CountsFrom;
    }

    public void CompleteImport(DateTimeOffset importedThrough, DateTimeOffset importedAt)
    {
        ImportedThrough = Latest(ImportedThrough, importedThrough);
        LastImportedAt = Latest(LastImportedAt, importedAt);
    }

    private static DateTimeOffset Latest(DateTimeOffset? current, DateTimeOffset next) =>
        current > next ? current.Value : next.ToUniversalTime();
}
