namespace Zbir.Infrastructure.Games;

public static class GameErrors
{
    public const string NotFound = "not_found";
    public const string OrganizerOnly = "organizer_only";
    public const string MemberNotFound = "member_not_found";
    public const string TeamNotFound = "team_not_found";
    public const string TeamCount = "team_count";
    public const string PlayerInTwoTeams = "player_in_two_teams";
    public const string TeamBalance = "team_balance";
    public const string TeamsInUse = "teams_in_use";
    public const string FormatInvalid = "format_invalid";
    public const string FormatLocked = "format_locked";
    public const string GameNotStarted = "game_not_started";
    public const string MatchNotFound = "match_not_found";
    public const string MatchInProgress = "match_in_progress";
    public const string MatchIdTaken = "match_id_taken";
    public const string TimeOutOfRange = "time_out_of_range";
    public const string RuleViolation = "rule_violation";
    public const string NotLatestMatch = "not_latest_match";
    public const string CannotRecord = "cannot_record";
    public const string AlreadyRecording = "already_recording";
    public const string RecordingNotFound = "recording_not_found";
    public const string TooManyActions = "too_many_actions";
    public const string MonthInvalid = "month_invalid";
    public const string ProposalLocked = "proposal_locked";
    public const string TooFewPlayers = "too_few_players";
    public const string VotingClosed = "voting_closed";
    public const string VoterAbsent = "voter_absent";
    public const string CandidateAbsent = "candidate_absent";
    public const string SelfVote = "self_vote";
    public const string ActionIdReused = "action_id_reused";
}
