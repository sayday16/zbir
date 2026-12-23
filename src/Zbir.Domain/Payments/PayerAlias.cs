using Zbir.Domain.Groups;

namespace Zbir.Domain.Payments;

public sealed class PayerAlias
{
    private PayerAlias(
        Guid id,
        Guid groupId,
        Guid memberId,
        string signature,
        Guid bankTransactionId,
        DateTimeOffset createdAt)
    {
        Id = id;
        GroupId = groupId;
        MemberId = memberId;
        Signature = signature;
        BankTransactionId = bankTransactionId;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public Guid MemberId { get; private set; }

    public string Signature { get; private set; }

    public Guid BankTransactionId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static PayerAlias Create(
        Member member,
        string signature,
        Guid bankTransactionId,
        DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(signature);

        return new PayerAlias(
            Guid.CreateVersion7(),
            member.GroupId,
            member.Id,
            signature,
            bankTransactionId,
            createdAt.ToUniversalTime());
    }
}
