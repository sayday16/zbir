namespace Zbir.Domain.Statistics;

public sealed record PlayerPair(Guid FirstMemberId, Guid SecondMemberId, int Matches, int Wins)
{
    public const int MinMatchesInMonth = 5;
    public const int MinMatchesOverall = 10;
}
