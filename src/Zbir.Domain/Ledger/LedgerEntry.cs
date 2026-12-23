using Zbir.Domain.Groups;

namespace Zbir.Domain.Ledger;

public sealed class LedgerEntry
{
    private LedgerEntry(
        Guid id,
        Guid groupId,
        Guid memberId,
        LedgerEntryKind kind,
        long amountKopecks,
        Guid? reversedEntryId,
        Guid? gameId,
        Guid? bankTransactionId,
        DateTimeOffset createdAt)
    {
        Id = id;
        GroupId = groupId;
        MemberId = memberId;
        Kind = kind;
        AmountKopecks = amountKopecks;
        ReversedEntryId = reversedEntryId;
        GameId = gameId;
        BankTransactionId = bankTransactionId;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private init; }

    public Guid GroupId { get; private init; }

    public Guid MemberId { get; private init; }

    public LedgerEntryKind Kind { get; private init; }

    public long AmountKopecks { get; private init; }

    public Guid? ReversedEntryId { get; private init; }

    public Guid? GameId { get; private init; }

    public Guid? BankTransactionId { get; private init; }

    public DateTimeOffset CreatedAt { get; private init; }

    public static LedgerEntry Charge(
        Member member,
        long kopecks,
        DateTimeOffset createdAt,
        Guid? gameId = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(kopecks);

        return Create(member, LedgerEntryKind.Charge, -kopecks, gameId, bankTransactionId: null, createdAt);
    }

    public static LedgerEntry Payment(
        Member member,
        long kopecks,
        DateTimeOffset createdAt,
        Guid? bankTransactionId = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(kopecks);

        return Create(member, LedgerEntryKind.Payment, kopecks, gameId: null, bankTransactionId, createdAt);
    }

    public LedgerEntry Reverse(DateTimeOffset createdAt)
    {
        if (Kind == LedgerEntryKind.Reversal)
        {
            throw new InvalidOperationException("A reversal cannot be reversed.");
        }

        return new LedgerEntry(
            Guid.CreateVersion7(),
            GroupId,
            MemberId,
            LedgerEntryKind.Reversal,
            -AmountKopecks,
            Id,
            GameId,
            BankTransactionId,
            createdAt.ToUniversalTime());
    }

    private static LedgerEntry Create(
        Member member,
        LedgerEntryKind kind,
        long amountKopecks,
        Guid? gameId,
        Guid? bankTransactionId,
        DateTimeOffset createdAt) =>
        new(
            Guid.CreateVersion7(),
            member.GroupId,
            member.Id,
            kind,
            amountKopecks,
            reversedEntryId: null,
            gameId,
            bankTransactionId,
            createdAt.ToUniversalTime());
}
