import { GameState, Goal, Match, RecorderAction, Substitution, Team, TeamPair } from '../core/models';
import { guestTeams, lastEvent, onBench, onField } from './substitutions';

export const OPENING_NUMBER = 1;
export const MAX_SIZE_GAP_AFTER_MOVE = 2;

const TEAMS_WITHOUT_ROTATION = 2;

type StartMatch = Extract<RecorderAction, { type: 'startMatch' }>;

export function currentMatch(matches: Match[]): Match | null {
  return matches.find(match => !match.isFinished) ?? null;
}

export function latestMatch(matches: Match[]): Match | null {
  return matches.at(-1) ?? null;
}

export function lastLiveGoal(match: Match): Goal | null {
  return match.goals.length > 0 && match.goals.every(goal => goal.elapsedMs !== null)
    ? match.goals.reduce((last, goal) => (goal.elapsedMs! > last.elapsedMs! ? goal : last))
    : null;
}

export function regularTimeMs(match: Pick<Match, 'format'>): number {
  return match.format.minutes * 60_000;
}

export function mustHaveWinner(number: number, teams: Team[]): boolean {
  return number === OPENING_NUMBER && teams.length > TEAMS_WITHOUT_ROTATION;
}

export function needsGoldenGoal(match: Match): boolean {
  return match.mustHaveWinner && match.firstScore === match.secondScore;
}

export function startMatch({ matches, teams, format }: GameState, action: StartMatch): Match | null {
  const first = teams.find(team => team.id === action.firstTeamId);
  const second = teams.find(team => team.id === action.secondTeamId);

  if (currentMatch(matches) || !first?.memberIds.length || !second?.memberIds.length || first === second) {
    return null;
  }

  const starters = [first, second].map(team => startersOf(team, action.benchMemberIds, format.playersOnField));

  if (starters.some(ids => ids.length === 0)) {
    return null;
  }

  const number = (latestMatch(matches)?.number ?? OPENING_NUMBER - 1) + 1;

  return {
    id: action.matchId,
    number,
    firstTeamId: first.id,
    secondTeamId: second.id,
    firstLineup: [...first.memberIds],
    secondLineup: [...second.memberIds],
    goals: [],
    firstScore: 0,
    secondScore: 0,
    startedAt: action.startedAt,
    durationMs: null,
    isFinished: false,
    winnerTeamId: null,
    format,
    mustHaveWinner: mustHaveWinner(number, teams),
    benchMemberIds: [...first.memberIds, ...second.memberIds].filter(id => !starters.flat().includes(id)),
    guestMemberIds: [],
    substitutions: [],
    pausedAt: null,
    pausedMs: 0
  };
}

function startersOf(team: Team, bench: string[] | null | undefined, playersOnField: number): string[] {
  return bench ? team.memberIds.filter(id => !bench.includes(id)).slice(0, playersOnField) : team.memberIds;
}

function isLaterThanEvents(match: Match, elapsedMs: number): boolean {
  return [...match.goals, ...match.substitutions].every(
    event => event.elapsedMs !== null && event.elapsedMs < elapsedMs
  );
}

export function elapsedAt(match: Match, nowMs: number): number {
  return match.startedAt ? Math.max(0, nowMs - Date.parse(match.startedAt) - match.pausedMs) : 0;
}

export function pauseMatch(match: Match, pausedAt: string): Match {
  const isOver = elapsedAt(match, Date.parse(pausedAt)) >= regularTimeMs(match) && !needsGoldenGoal(match);

  return match.isFinished || match.pausedAt || isOver ? match : { ...match, pausedAt };
}

export function resumeMatch(match: Match, resumedAt: string): Match {
  const pauseMs = match.pausedAt ? Date.parse(resumedAt) - Date.parse(match.pausedAt) : -1;

  return match.isFinished || pauseMs < 0 ? match : { ...match, pausedAt: null, pausedMs: match.pausedMs + pauseMs };
}

export function scoreGoal(match: Match, memberId: string, elapsedMs: number): Match {
  const isGoldenGoal = elapsedMs >= regularTimeMs(match);
  const isPlaying = [match.firstLineup, match.secondLineup].some(lineup => onField(lineup, match).includes(memberId));
  const isStopped = match.isFinished || match.pausedAt !== null;

  if (isStopped || !isPlaying || !isLaterThanEvents(match, elapsedMs) || (isGoldenGoal && !needsGoldenGoal(match))) {
    return match;
  }

  const scored = withGoals(match, [...match.goals, { memberId, elapsedMs }]);
  const isDecided = isGoldenGoal || Math.max(scored.firstScore, scored.secondScore) === match.format.goalLimit;

  return isDecided ? finish(scored, elapsedMs) : scored;
}

export function substitute(current: Match, substitution: Substitution, teams: Team[]): Match {
  const match = withGuest(current, substitution, teams);
  const { outMemberId, inMemberId, elapsedMs } = substitution;
  const lineup = [match.firstLineup, match.secondLineup].find(ids => onField(ids, match).includes(outMemberId));
  const isLatest = isLaterThanEvents(match, elapsedMs);
  const isOver = elapsedMs >= regularTimeMs(match) && !needsGoldenGoal(match);

  return match.isFinished || isOver || !isLatest || !lineup || !onBench(lineup, match).includes(inMemberId)
    ? current
    : { ...match, substitutions: [...match.substitutions, { outMemberId, inMemberId, elapsedMs }] };
}

export function undoSubstitution(match: Match): Match {
  const last = lastEvent(match)?.substitution;

  if (match.isFinished || !last) {
    return match;
  }

  const substitutions = match.substitutions.slice(0, -1);
  const isGuestGone =
    match.guestMemberIds.includes(last.inMemberId) &&
    substitutions.every(({ inMemberId }) => inMemberId !== last.inMemberId);
  const without = (ids: string[]) => (isGuestGone ? ids.filter(id => id !== last.inMemberId) : ids);

  return {
    ...match,
    substitutions,
    firstLineup: without(match.firstLineup),
    secondLineup: without(match.secondLineup),
    benchMemberIds: without(match.benchMemberIds),
    guestMemberIds: without(match.guestMemberIds)
  };
}

function withGuest(match: Match, { outMemberId, inMemberId }: Substitution, teams: Team[]): Match {
  if (!guestTeams(teams, match).some(team => team.memberIds.includes(inMemberId))) {
    return match;
  }

  const join = (lineup: string[]) => (lineup.includes(outMemberId) ? [...lineup, inMemberId] : lineup);

  return {
    ...match,
    firstLineup: join(match.firstLineup),
    secondLineup: join(match.secondLineup),
    benchMemberIds: [...match.benchMemberIds, inMemberId],
    guestMemberIds: [...match.guestMemberIds, inMemberId]
  };
}

export function finishByTime(match: Match, elapsedMs: number): Match {
  return match.isFinished || match.pausedAt || elapsedMs < regularTimeMs(match) || needsGoldenGoal(match)
    ? match
    : finish(match, regularTimeMs(match));
}

export function undoGoal(match: Match): Match {
  const lastGoal = lastLiveGoal(match);

  if (!lastGoal) {
    return match;
  }

  const undone = withGoals(match, match.goals.filter(goal => goal !== lastGoal));

  return lastGoal.elapsedMs === match.durationMs || needsGoldenGoal(undone)
    ? { ...undone, durationMs: null, isFinished: false, winnerTeamId: null }
    : withWinner(undone);
}

export function canMove(teams: Team[], memberId: string, teamId: string): boolean {
  const from = teams.find(team => team.memberIds.includes(memberId));
  const to = teams.find(team => team.id === teamId);

  if (!to || from === to) {
    return false;
  }

  const remaining = (from?.memberIds.length ?? 0) - 1;

  return !from || (remaining > 0 && to.memberIds.length + 1 - remaining <= MAX_SIZE_GAP_AFTER_MOVE);
}

export function nextPair(teams: Team[], matches: Match[]): TeamPair | null {
  if (currentMatch(matches)) {
    return null;
  }

  const ordered = [...teams].sort((left, right) => left.number - right.number);
  const history = [...matches].sort((left, right) => right.number - left.number);
  const last = history[0];

  if (!last || ordered.length === TEAMS_WITHOUT_ROTATION) {
    return ordered.length < 2 ? null : { firstTeamId: ordered[0]!.id, secondTeamId: ordered[1]!.id };
  }

  const stayingTeamId = last.winnerTeamId ?? fresherTeamId(last, history);
  const enteringTeam = ordered
    .filter(team => !hasTeam(last, team.id))
    .sort((left, right) => lastMatchNumber(left.id, history) - lastMatchNumber(right.id, history))[0];

  return stayingTeamId && enteringTeam
    ? { firstTeamId: stayingTeamId, secondTeamId: enteringTeam.id }
    : null;
}

function fresherTeamId(last: Match, history: Match[]): string | null {
  const firstStreak = streakOnField(last.firstTeamId, history);
  const secondStreak = streakOnField(last.secondTeamId, history);

  if (firstStreak === secondStreak) {
    return null;
  }

  return firstStreak < secondStreak ? last.firstTeamId : last.secondTeamId;
}

function streakOnField(teamId: string, history: Match[]): number {
  const satOut = history.findIndex(match => !hasTeam(match, teamId));

  return satOut === -1 ? history.length : satOut;
}

function lastMatchNumber(teamId: string, history: Match[]): number {
  return history.find(match => hasTeam(match, teamId))?.number ?? 0;
}

function hasTeam(match: Match, teamId: string): boolean {
  return match.firstTeamId === teamId || match.secondTeamId === teamId;
}

function withGoals(match: Match, goals: Goal[]): Match {
  return {
    ...match,
    goals,
    firstScore: goals.filter(goal => match.firstLineup.includes(goal.memberId)).length,
    secondScore: goals.filter(goal => match.secondLineup.includes(goal.memberId)).length
  };
}

function finish(match: Match, durationMs: number): Match {
  return withWinner({ ...match, durationMs, isFinished: true });
}

function withWinner(match: Match): Match {
  if (!match.isFinished || match.firstScore === match.secondScore) {
    return { ...match, winnerTeamId: null };
  }

  return { ...match, winnerTeamId: match.firstScore > match.secondScore ? match.firstTeamId : match.secondTeamId };
}
