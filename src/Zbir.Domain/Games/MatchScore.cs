namespace Zbir.Domain.Games;

public readonly record struct MatchScore(int First, int Second)
{
    public bool IsDraw => First == Second;

    public int Highest => Math.Max(First, Second);

    public int Difference => Math.Abs(First - Second);

    public MatchSide? Winner => IsDraw ? null : First > Second ? MatchSide.First : MatchSide.Second;
}
