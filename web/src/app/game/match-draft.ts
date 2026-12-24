import { formatElapsed, parseElapsed } from '../core/format';
import { Match, MatchReport, Team } from '../core/models';
import { GOALS_TO_WIN, OPENING_NUMBER, REGULAR_TIME_MS } from './match-rules';

export interface GoalDraft {
  id: string;
  memberId: string;
  time: string;
  savedMs: number | null;
}

export interface MatchDraft {
  matchId: string | null;
  number: number;
  firstTeamId: string;
  secondTeamId: string;
  firstLineup: string[];
  secondLineup: string[];
  goals: GoalDraft[];
  duration: string;
  savedDurationMs: number | null;
}

export function draftOf(match: Match): MatchDraft {
  return {
    matchId: match.id,
    number: match.number,
    firstTeamId: match.firstTeamId,
    secondTeamId: match.secondTeamId,
    firstLineup: match.firstLineup,
    secondLineup: match.secondLineup,
    goals: match.goals.map(goal => ({
      id: crypto.randomUUID(),
      memberId: goal.memberId,
      time: timeText(goal.elapsedMs),
      savedMs: goal.elapsedMs
    })),
    duration: timeText(match.durationMs),
    savedDurationMs: match.durationMs
  };
}

export function newDraft(number: number, first: Team, second: Team): MatchDraft {
  return {
    matchId: null,
    number,
    firstTeamId: first.id,
    secondTeamId: second.id,
    firstLineup: first.memberIds,
    secondLineup: second.memberIds,
    goals: [],
    duration: '',
    savedDurationMs: null
  };
}

export function scoreOf(draft: MatchDraft): [number, number] {
  return [draft.firstLineup, draft.secondLineup].map(
    lineup => draft.goals.filter(goal => lineup.includes(goal.memberId)).length
  ) as [number, number];
}

export function findProblem(draft: MatchDraft): string | null {
  const [first, second] = scoreOf(draft);
  const durationMs = toMilliseconds(draft.duration, draft.savedDurationMs);
  const isOpening = draft.number === OPENING_NUMBER;

  if (draft.firstLineup.length === 0 || draft.secondLineup.length === 0) {
    return 'У кожній команді має бути хоча б один гравець.';
  }

  if (first + second !== draft.goals.length) {
    return 'Вибери автора кожного гола зі складу матчу.';
  }

  if (Math.max(first, second) > GOALS_TO_WIN || Math.min(first, second) === GOALS_TO_WIN) {
    return 'Матч закінчується, коли одна команда забиває 2 голи.';
  }

  if (isOpening && first === second) {
    return 'Перший матч вечора не може закінчитися внічию.';
  }

  if (draft.duration.trim() && durationMs === null) {
    return 'Тривалість запиши як 6:45 або залиш порожньою.';
  }

  if (draft.goals.some(goal => goal.time.trim() && parseElapsed(goal.time) === null)) {
    return 'Час гола запиши як 3:20 або залиш порожнім.';
  }

  if (durationMs === 0) {
    return 'Тривалість має бути більшою за нуль.';
  }

  if (durationMs !== null && durationMs > REGULAR_TIME_MS && !(isOpening && Math.abs(first - second) === 1)) {
    return 'Довше за 7 хвилин може тривати лише перший матч, який вирішив останній гол.';
  }

  return durationMs !== null && draft.goals.some(goal => (goalTime(goal, durationMs) ?? 0) > durationMs)
    ? 'Гол не може бути пізніше за кінець матчу.'
    : null;
}

export function reportOf(draft: MatchDraft): MatchReport {
  const durationMs = toMilliseconds(draft.duration, draft.savedDurationMs);

  return {
    firstLineup: draft.firstLineup,
    secondLineup: draft.secondLineup,
    goals: draft.goals.map(goal => ({ memberId: goal.memberId, elapsedMs: goalTime(goal, durationMs) })),
    durationMs
  };
}

function goalTime(goal: GoalDraft, durationMs: number | null): number | null {
  const elapsedMs = toMilliseconds(goal.time, goal.savedMs);

  return elapsedMs !== null && durationMs !== null && formatElapsed(elapsedMs) === formatElapsed(durationMs)
    ? Math.min(elapsedMs, durationMs)
    : elapsedMs;
}

function toMilliseconds(text: string, savedMs: number | null): number | null {
  return text === timeText(savedMs) ? savedMs : parseElapsed(text);
}

function timeText(milliseconds: number | null): string {
  return milliseconds === null ? '' : formatElapsed(milliseconds);
}
