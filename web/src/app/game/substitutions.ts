import { Goal, Match, Substitution, Team } from '../core/models';

type Field = Pick<Match, 'benchMemberIds' | 'substitutions'>;

export type MatchEvent = { goal: Goal; substitution?: undefined } | { substitution: Substitution; goal?: undefined };

export function onField(lineup: string[], { benchMemberIds, substitutions }: Field): string[] {
  return substitutions.reduce(
    (field, { outMemberId, inMemberId }) => field.map(id => (id === outMemberId ? inMemberId : id)),
    lineup.filter(id => !benchMemberIds.includes(id))
  );
}

export function onBench(lineup: string[], match: Field): string[] {
  const field = onField(lineup, match);

  return lineup.filter(id => !field.includes(id));
}

export function guestTeams(teams: Team[], match: Pick<Match, 'firstLineup' | 'secondLineup'>): Team[] {
  const lineup = [...match.firstLineup, ...match.secondLineup];

  return teams
    .map(team => ({ ...team, memberIds: team.memberIds.filter(id => !lineup.includes(id)) }))
    .filter(team => team.memberIds.length > 0);
}

export function hasPlayed(memberId: string, { benchMemberIds, substitutions }: Field): boolean {
  return !benchMemberIds.includes(memberId) || substitutions.some(({ inMemberId }) => inMemberId === memberId);
}

export function lastEvent(match: Match): MatchEvent | null {
  if (match.goals.some(goal => goal.elapsedMs === null)) {
    return null;
  }

  const goal = match.goals.length > 0 ? match.goals.reduce((last, next) => (next.elapsedMs! > last.elapsedMs! ? next : last)) : null;
  const substitution = match.substitutions.at(-1);

  if (substitution && (!goal || substitution.elapsedMs > goal.elapsedMs!)) {
    return { substitution };
  }

  return goal && { goal };
}

export function suggestBench(team: Team, matches: Match[], playersOnField: number): string[] {
  const spare = team.memberIds.length - playersOnField;

  if (spare <= 0) {
    return [];
  }

  const last = matches.filter(match => match.firstTeamId === team.id || match.secondTeamId === team.id).at(-1);
  const benched = last ? onBench([...last.firstLineup, ...last.secondLineup], last) : [];
  const ordered = [
    ...team.memberIds.filter(id => !benched.includes(id)),
    ...team.memberIds.filter(id => benched.includes(id))
  ];

  return ordered.slice(-spare);
}
