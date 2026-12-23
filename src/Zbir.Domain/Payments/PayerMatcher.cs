using Zbir.Domain.Groups;

namespace Zbir.Domain.Payments;

public sealed class PayerMatcher(
    IReadOnlyCollection<Member> members,
    IReadOnlyCollection<PayerAlias> aliases,
    Guid? jarOwnerId,
    bool creditsFullNameMatch)
{
    private readonly (Guid Id, PersonName Name)[] _names =
        [.. members.Select(member => (member.Id, PersonName.Parse(member.DisplayName)))];

    public PayerMatch Match(string? signature)
    {
        if (signature is null)
        {
            return new PayerMatch(null, []);
        }

        if (PayerSignature.IsOwnerCard(signature) && jarOwnerId is { } ownerId)
        {
            return new PayerMatch(ownerId, [ownerId]);
        }

        var payerName = PersonName.Parse(signature);
        var confirmed = aliases
            .Where(alias => alias.Signature == signature)
            .Select(alias => alias.MemberId)
            .Distinct()
            .ToArray();
        var namesakes = _names.Where(entry => entry.Name.IsSameFullName(payerName)).Select(entry => entry.Id);
        var similar = _names.Where(entry => entry.Name.SharesWordWith(payerName)).Select(entry => entry.Id);
        Guid[] candidates = [.. confirmed.Union(namesakes)];
        var isTrusted = candidates.Length == 1 && (confirmed.Length == 1 || creditsFullNameMatch);

        return new PayerMatch(isTrusted ? candidates[0] : null, [.. candidates.Union(similar)]);
    }
}
