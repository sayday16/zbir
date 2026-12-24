import { formatElapsed, parseElapsed } from '../core/format';
import { Match, MatchFormat, MatchReport, Substitution, Team } from '../core/models';
import { goalsText } from './match-format';
import { regularTimeMs } from './match-rules';
import { hasPlayed, onBench, onField } from './substitutions';

export interface GoalDraft {
  id: string;
  memberId: string;
  time: string;
  savedMs: number | null;
}

export interface SubstitutionDraft {
  id: string;
  outMemberId: string;
  inMemberId: string;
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
  benchMemberIds: string[];
  substitutions: SubstitutionDraft[];
  fieldLimit: number;
  duration: string;
  savedDurationMs: number | null;
  format: MatchFormat;
  mustHaveWinner: boolean;
}

export function draftOf(match: Match): MatchDraft {
  const starters = [match.firstLineup, match.secondLineup].map(lineup => startersOf(lineup, match).length);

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
    benchMemberIds: match.benchMemberIds,
    substitutions: match.substitutions.map(({ outMemberId, inMemberId, elapsedMs }) => ({
      id: crypto.randomUUID(),
      outMemberId,
      inMemberId,
      time: timeText(elapsedMs),
      savedMs: elapsedMs
    })),
    fieldLimit: Math.max(match.format.playersOnField, ...starters),
    duration: timeText(match.durationMs),
    savedDurationMs: match.durationMs,
    format: match.format,
    mustHaveWinner: match.mustHaveWinner
  };
}

export function newDraft(
  { number, format, mustHaveWinner }: Pick<MatchDraft, 'number' | 'format' | 'mustHaveWinner'>,
  first: Team,
  second: Team
): MatchDraft {
  return {
    matchId: null,
    number,
    firstTeamId: first.id,
    secondTeamId: second.id,
    firstLineup: first.memberIds,
    secondLineup: second.memberIds,
    goals: [],
    benchMemberIds: [],
    substitutions: [],
    fieldLimit: format.playersOnField,
    duration: '',
    savedDurationMs: null,
    format,
    mustHaveWinner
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
  const { goalLimit, minutes } = draft.format;

  if (draft.firstLineup.length === 0 || draft.secondLineup.length === 0) {
    return 'У кожній команді має бути хоча б один гравець.';
  }

  if (first + second !== draft.goals.length) {
    return 'Вибери автора кожного гола зі складу матчу.';
  }

  if (goalLimit !== null && (Math.max(first, second) > goalLimit || Math.min(first, second) === goalLimit)) {
    return `Матч триває до ${goalsText(goalLimit)} однієї команди.`;
  }

  if (draft.mustHaveWinner && first === second) {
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

  if (
    durationMs !== null &&
    durationMs > regularTimeMs(draft) &&
    !(draft.mustHaveWinner && Math.abs(first - second) === 1)
  ) {
    return draft.mustHaveWinner
      ? `Довше за ${minutes} хв перший матч триває, лише якщо його вирішив останній гол.`
      : `Матч триває не довше за ${minutes} хв.`;
  }

  if (durationMs !== null && draft.goals.some(goal => (eventTime(goal, durationMs) ?? 0) > durationMs)) {
    return 'Гол не може бути пізніше за кінець матчу.';
  }

  return findFieldProblem(draft, durationMs);
}

function findFieldProblem(draft: MatchDraft, durationMs: number | null): string | null {
  const lineups = [draft.firstLineup, draft.secondLineup];
  const starters = lineups.map(lineup => startersOf(lineup, draft).length);

  if (starters.some(count => count > draft.fieldLimit)) {
    return `Одночасно на полі з команди може бути не більше ніж ${draft.fieldLimit}. Познач, хто починав на лавці.`;
  }

  if (starters.includes(0)) {
    return 'У кожній команді хтось має починати на полі.';
  }

  if (draft.substitutions.some(item => parseElapsed(item.time) === null)) {
    return 'Час заміни запиши як 3:20.';
  }

  const report = reportOf(draft);

  if (durationMs !== null && report.substitutions.some(item => item.elapsedMs > durationMs)) {
    return 'Заміна не може бути пізніше за кінець матчу.';
  }

  const isPossible = report.substitutions.every(({ outMemberId, inMemberId }, index) => {
    const before = { ...report, substitutions: report.substitutions.slice(0, index) };

    return lineups.some(
      lineup => onField(lineup, before).includes(outMemberId) && onBench(lineup, before).includes(inMemberId)
    );
  });

  if (!isPossible) {
    return 'Перевір заміни: виходить гравець з поля, заходить гравець з лавки тієї ж команди.';
  }

  return report.goals.every(goal => hasPlayed(goal.memberId, report))
    ? null
    : 'Гол не міг забити гравець, який увесь матч був на лавці.';
}

function startersOf(lineup: string[], { benchMemberIds }: Pick<MatchDraft, 'benchMemberIds'>): string[] {
  return lineup.filter(id => !benchMemberIds.includes(id));
}

export function reportOf(draft: MatchDraft): MatchReport {
  const durationMs = toMilliseconds(draft.duration, draft.savedDurationMs);

  return {
    firstLineup: draft.firstLineup,
    secondLineup: draft.secondLineup,
    goals: draft.goals.map(goal => ({ memberId: goal.memberId, elapsedMs: eventTime(goal, durationMs) })),
    durationMs,
    benchMemberIds: draft.benchMemberIds,
    substitutions: substitutionsOf(draft, durationMs)
  };
}

function substitutionsOf(draft: MatchDraft, durationMs: number | null): Substitution[] {
  const ordered = draft.substitutions
    .map(item => ({
      outMemberId: item.outMemberId,
      inMemberId: item.inMemberId,
      elapsedMs: eventTime(item, durationMs) ?? 0
    }))
    .sort((left, right) => left.elapsedMs - right.elapsedMs);
  let previousMs = -1;

  return ordered.map(item => {
    previousMs = Math.max(previousMs + 1, item.elapsedMs);

    return { ...item, elapsedMs: previousMs };
  });
}

function eventTime(event: { time: string; savedMs: number | null }, durationMs: number | null): number | null {
  const elapsedMs = toMilliseconds(event.time, event.savedMs);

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
