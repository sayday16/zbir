using Zbir.Domain.Games;
using Zbir.Domain.Groups;

namespace Zbir.Domain.Recording;

public static class RecorderEligibility
{
    public static bool CanRecord(
        Member member,
        Group group,
        Game game,
        IReadOnlyCollection<Match> matches)
    {
        if (member.GroupId != game.GroupId || group.Id != game.GroupId || member.TelegramUserId is null)
        {
            return false;
        }

        if (member.TelegramUserId == group.OrganizerTelegramId)
        {
            return true;
        }

        return game.Players.SingleOrDefault(player => player.MemberId == member.Id) is { } player
            && (game.Teams.Count == Game.MinTeams || IsSitting(player, game, matches));
    }

    private static bool IsSitting(TeamPlayer player, Game game, IReadOnlyCollection<Match> matches)
    {
        if (matches.SingleOrDefault(match => !match.IsFinished) is { } match)
        {
            return player.TeamId != match.FirstTeamId
                && player.TeamId != match.SecondTeamId
                && match.Players.All(playing => playing.MemberId != player.MemberId);
        }

        return TeamRotation.NextPair(game.Teams, matches) is not var (first, second)
            || player.TeamId != first.Id && player.TeamId != second.Id;
    }
}
