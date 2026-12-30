export interface MatchFormat {
  minutes: number;
  goalLimit: number | null;
  playersOnField: number;
}

export interface GroupSummary {
  id: string;
  name: string;
  isOrganizer: boolean;
  format: MatchFormat;
  teamCount: number;
}

export interface PlayerRow {
  memberId: string;
  displayName: string;
  gamesAttended: number;
  matches: number;
  wins: number;
  goals: number;
  knownPlayTimeMs: number;
  matchesWithUnknownTime: number;
  longestStreak: number;
}

export interface LeaderRow {
  place: number;
  memberId: string;
  value: number;
}

export interface PairRow {
  place: number;
  firstMemberId: string;
  secondMemberId: string;
  matches: number;
  wins: number;
}

export interface GroupStatistics {
  memberId: string;
  month: string | null;
  months: string[];
  players: PlayerRow[];
  scorers: LeaderRow[];
  winners: LeaderRow[];
  streaks: LeaderRow[];
  minPairMatches: number;
  pairs: PairRow[];
}

export interface GameSummary {
  id: string;
  startsAt: string;
}

export interface ChatSummary {
  peopleCount: number | null;
  joinedCount: number;
}

export interface GameMember {
  id: string;
  name: string;
  willCome: boolean | null;
  hasAttended: boolean;
  canRecord: boolean;
}

export interface Team {
  id: string;
  number: number;
  memberIds: string[];
}

export interface TeamPair {
  firstTeamId: string;
  secondTeamId: string;
}

export interface Goal {
  memberId: string;
  elapsedMs: number | null;
}

export interface Substitution {
  outMemberId: string;
  inMemberId: string;
  elapsedMs: number;
}

export interface Match {
  id: string;
  number: number;
  firstTeamId: string;
  secondTeamId: string;
  firstLineup: string[];
  secondLineup: string[];
  goals: Goal[];
  firstScore: number;
  secondScore: number;
  startedAt: string | null;
  durationMs: number | null;
  isFinished: boolean;
  winnerTeamId: string | null;
  format: MatchFormat;
  mustHaveWinner: boolean;
  benchMemberIds: string[];
  guestMemberIds: string[];
  substitutions: Substitution[];
  pausedAt: string | null;
  pausedMs: number;
}

export interface Recording {
  memberId: string;
  startedAt: string;
  lastActionAt: string | null;
  mySessionId: string | null;
}

export interface Voting {
  phase: 'waiting' | 'open' | 'finished';
  startsAt: string;
  endsAt: string;
  voterCount: number;
  myCandidateId: string | null;
  winnerIds: string[];
  winnerVotes: number;
}

export interface GameState {
  id: string;
  groupId: string;
  startsAt: string;
  serverTime: string;
  myMemberId: string;
  isOrganizer: boolean;
  format: MatchFormat;
  teamCount: number;
  members: GameMember[];
  teams: Team[];
  matches: Match[];
  nextPair: TeamPair | null;
  recording: Recording | null;
  canRecord: boolean;
  lateActionCount: number;
  previousLineups: string[][];
  voting?: Voting;
}

export type RecorderAction =
  | {
      type: 'startMatch';
      id: string;
      matchId: string;
      firstTeamId: string;
      secondTeamId: string;
      startedAt: string;
      benchMemberIds?: string[] | null;
    }
  | { type: 'cancelMatch'; id: string; matchId: string }
  | { type: 'scoreGoal'; id: string; matchId: string; memberId: string; elapsedMs: number }
  | { type: 'undoGoal'; id: string; matchId: string }
  | {
      type: 'substitute';
      id: string;
      matchId: string;
      outMemberId: string;
      inMemberId: string;
      elapsedMs: number;
    }
  | { type: 'undoSubstitution'; id: string; matchId: string }
  | { type: 'pauseMatch'; id: string; matchId: string; pausedAt: string }
  | { type: 'resumeMatch'; id: string; matchId: string; resumedAt: string }
  | { type: 'finishByTime'; id: string; matchId: string; elapsedMs: number }
  | { type: 'movePlayer'; id: string; memberId: string; teamId: string }
  | { type: 'handOver'; id: string; memberId: string };

export interface ActionResult {
  id: string;
  outcome: 'applied' | 'rejected' | 'late';
  reason: string | null;
}

export interface ActionsResponse {
  results: ActionResult[];
  state: GameState;
}

export interface TeamProposal {
  lineups: string[][];
}

export interface LateAction {
  memberId: string;
  receivedAt: string;
  action: RecorderAction;
}

export interface MatchReport {
  firstLineup: string[];
  secondLineup: string[];
  goals: Goal[];
  durationMs: number | null;
  benchMemberIds: string[];
  substitutions: Substitution[];
}

export interface PlayedMatch {
  id: string;
  firstTeamId: string;
  secondTeamId: string;
  report: MatchReport;
}
