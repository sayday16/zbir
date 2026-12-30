import { GameState, Match, MatchFormat } from '../app/core/models';

export const SESSION = 'session-1';
export const START = Date.parse('2026-01-19T18:00:00Z');

export const FORMAT: MatchFormat = { minutes: 7, goalLimit: 2, playersOnField: 5 };
export const LONG_FORMAT: MatchFormat = { minutes: 60, goalLimit: null, playersOnField: 5 };

export function createGame(changes: Partial<GameState> = {}): GameState {
  const ids = ['a1', 'a2', 'b1', 'b2', 'c1', 'c2'];

  return {
    id: 'game',
    groupId: 'group',
    startsAt: new Date(START).toISOString(),
    serverTime: new Date(Date.now()).toISOString(),
    myMemberId: 'c1',
    isOrganizer: false,
    format: FORMAT,
    teamCount: 3,
    members: ids.map(id => ({ id, name: `Гравець ${id}`, willCome: true, hasAttended: false, canRecord: true })),
    teams: ['a', 'b', 'c'].map((id, index) => ({ id, number: index + 1, memberIds: [`${id}1`, `${id}2`] })),
    matches: [],
    nextPair: { firstTeamId: 'a', secondTeamId: 'b' },
    recording: { memberId: 'c1', startedAt: '', lastActionAt: null, mySessionId: SESSION },
    canRecord: true,
    lateActionCount: 0,
    previousLineups: [],
    voting: {
      phase: 'waiting',
      startsAt: '2026-01-19T20:00:00Z',
      endsAt: '2026-01-20T18:00:00Z',
      voterCount: 0,
      myCandidateId: null,
      winnerIds: [],
      winnerVotes: 0
    },
    ...changes
  };
}

export function createMatch(changes: Partial<Match> = {}): Match {
  return {
    id: 'match',
    number: 2,
    firstTeamId: 'a',
    secondTeamId: 'b',
    firstLineup: ['a1', 'a2'],
    secondLineup: ['b1', 'b2'],
    goals: [],
    firstScore: 0,
    secondScore: 0,
    startedAt: new Date(START).toISOString(),
    durationMs: null,
    isFinished: false,
    winnerTeamId: null,
    format: FORMAT,
    mustHaveWinner: changes.number === 1,
    benchMemberIds: [],
    guestMemberIds: [],
    substitutions: [],
    pausedAt: null,
    pausedMs: 0,
    ...changes
  };
}
