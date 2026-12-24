import { MatchFormat } from '../core/models';

export const MAX_MINUTES = 120;
export const MAX_GOAL_LIMIT = 20;
export const MAX_PLAYERS_ON_FIELD = 11;
export const TEAM_COUNTS = [2, 3, 4];

export interface FormatDraft {
  minutes: string;
  goalLimit: string;
  hasGoalLimit: boolean;
  playersOnField: string;
}

export function draftOfFormat(format: MatchFormat): FormatDraft {
  return {
    minutes: `${format.minutes}`,
    goalLimit: `${format.goalLimit ?? 2}`,
    hasGoalLimit: format.goalLimit !== null,
    playersOnField: `${format.playersOnField}`
  };
}

export function findFormatProblem(draft: FormatDraft): string | null {
  if (!isInRange(draft.minutes, MAX_MINUTES)) {
    return `Тривалість: ціле число від 1 до ${MAX_MINUTES} хвилин.`;
  }

  if (draft.hasGoalLimit && !isInRange(draft.goalLimit, MAX_GOAL_LIMIT)) {
    return `Ліміт голів: ціле число від 1 до ${MAX_GOAL_LIMIT}.`;
  }

  return isInRange(draft.playersOnField, MAX_PLAYERS_ON_FIELD)
    ? null
    : `Гравців на полі: ціле число від 1 до ${MAX_PLAYERS_ON_FIELD}.`;
}

export function formatOf(draft: FormatDraft): MatchFormat {
  return {
    minutes: Number(draft.minutes),
    goalLimit: draft.hasGoalLimit ? Number(draft.goalLimit) : null,
    playersOnField: Number(draft.playersOnField)
  };
}

export function formatText(format: MatchFormat): string {
  const goals = format.goalLimit === null ? 'без ліміту голів' : `до ${goalsText(format.goalLimit)}`;

  return `${format.minutes} хв, ${goals}, гравців на полі: ${format.playersOnField}`;
}

export function goalsText(count: number): string {
  return `${count} ${count === 1 ? 'гола' : 'голів'}`;
}

function isInRange(text: string, max: number): boolean {
  const value = Number(text);

  return /^\d+$/.test(text.trim()) && value >= 1 && value <= max;
}
