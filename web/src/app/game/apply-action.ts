import { GameState, Match, RecorderAction } from '../core/models';
import {
  canMove,
  currentMatch,
  finishByTime,
  latestMatch,
  nextPair,
  pauseMatch,
  resumeMatch,
  scoreGoal,
  startMatch,
  substitute,
  undoGoal,
  undoSubstitution
} from './match-rules';

export function applyAction(state: GameState, action: RecorderAction): GameState {
  switch (action.type) {
    case 'startMatch': {
      const match = startMatch(state, action);

      return match ? withMatches(state, [...state.matches, match]) : state;
    }
    case 'cancelMatch': {
      const match = currentMatch(state.matches);

      return match?.id === action.matchId && match.goals.length === 0 && match.substitutions.length === 0
        ? withMatches(state, state.matches.filter(other => other !== match))
        : state;
    }
    case 'scoreGoal':
      return changeLatest(state, action.matchId, match => scoreGoal(match, action.memberId, action.elapsedMs));
    case 'undoGoal':
      return changeLatest(state, action.matchId, undoGoal);
    case 'substitute':
      return changeLatest(state, action.matchId, match => substitute(match, action, state.teams));
    case 'undoSubstitution':
      return changeLatest(state, action.matchId, undoSubstitution);
    case 'pauseMatch':
      return changeLatest(state, action.matchId, match => pauseMatch(match, action.pausedAt));
    case 'resumeMatch':
      return changeLatest(state, action.matchId, match => resumeMatch(match, action.resumedAt));
    case 'finishByTime':
      return changeLatest(state, action.matchId, match => finishByTime(match, action.elapsedMs));
    case 'movePlayer':
      if (!canMove(state.teams, action.memberId, action.teamId)) {
        return state;
      }

      return {
        ...state,
        teams: state.teams.map(team => {
          const others = team.memberIds.filter(id => id !== action.memberId);

          return { ...team, memberIds: team.id === action.teamId ? [...others, action.memberId] : others };
        })
      };
    case 'handOver':
      return state.recording
        ? { ...state, recording: { ...state.recording, memberId: action.memberId, mySessionId: null } }
        : state;
  }
}

function changeLatest(state: GameState, matchId: string, change: (match: Match) => Match): GameState {
  const latest = latestMatch(state.matches);

  return latest?.id === matchId
    ? withMatches(state, [...state.matches.slice(0, -1), change(latest)])
    : state;
}

function withMatches(state: GameState, matches: Match[]): GameState {
  return { ...state, matches, nextPair: nextPair(state.teams, matches) };
}
