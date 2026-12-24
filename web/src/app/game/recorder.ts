import { computed, signal } from '@angular/core';
import { Match, RecorderAction } from '../core/models';
import { GameStore } from './game-store';
import { currentMatch, lastLiveGoal, latestMatch, needsGoldenGoal, regularTimeMs } from './match-rules';

export const GRACE_MS = 15_000;
export const REOPEN_MS = 60_000;

const LATE_GOAL_BEFORE_END_MS = 1000;
const REPEATED_TAP_MS = 600;

export type MatchPhase = 'regular' | 'grace' | 'golden';

type NewAction = RecorderAction extends infer Action
  ? Action extends RecorderAction
    ? Omit<Action, 'id'>
    : never
  : never;

export class Recorder {
  private lastTapAt = -Infinity;
  private alarmedMatchId: string | null = null;
  private readonly extension = signal<{ matchId: string; endsAtMs: number } | null>(null);

  readonly isMine = computed(() => !!this.store.state()?.recording?.mySessionId);
  readonly match = computed(() => currentMatch(this.store.state()?.matches ?? []));

  readonly undoableGoal = computed(() => {
    const match = this.match();
    const goal = match && lastLiveGoal(match);

    return goal ? { matchId: match.id, memberId: goal.memberId } : null;
  });

  constructor(
    private readonly store: GameStore,
    private readonly alarm: () => void
  ) {}

  elapsed(match: Match): number {
    return match.startedAt ? Math.max(0, this.store.serverNow() - Date.parse(match.startedAt)) : 0;
  }

  phase(match: Match): MatchPhase {
    if (this.elapsed(match) < regularTimeMs(match)) {
      return 'regular';
    }

    return needsGoldenGoal(match) ? 'golden' : 'grace';
  }

  graceLeft(match: Match): number {
    return Math.max(0, this.graceEnd(match) - this.elapsed(match));
  }

  start(firstTeamId: string, secondTeamId: string): void {
    if (this.isRepeatedTap()) {
      return;
    }

    this.record({
      type: 'startMatch',
      matchId: crypto.randomUUID(),
      firstTeamId,
      secondTeamId,
      startedAt: new Date(this.store.serverNow()).toISOString()
    });
  }

  score(memberId: string): void {
    const match = this.match();

    if (!match || this.isRepeatedTap()) {
      return;
    }

    const afterLastGoal = Math.max(-1, ...match.goals.map(goal => goal.elapsedMs ?? -1)) + 1;
    const elapsedMs =
      this.phase(match) === 'grace'
        ? regularTimeMs(match) - LATE_GOAL_BEFORE_END_MS
        : Math.floor(this.elapsed(match));
    this.record({
      type: 'scoreGoal',
      matchId: match.id,
      memberId,
      elapsedMs: Math.max(afterLastGoal, elapsedMs)
    });
  }

  reopenLeft(match: Match): number {
    const isDecidedByGoal = match.durationMs !== null && lastLiveGoal(match)?.elapsedMs === match.durationMs;

    return isDecidedByGoal ? Math.max(0, match.durationMs! + REOPEN_MS - this.elapsed(match)) : 0;
  }

  undo(): void {
    const goal = this.undoableGoal();

    if (goal && !this.isRepeatedTap()) {
      this.undoGoal(goal.matchId);
    }
  }

  reopen(): void {
    const latest = latestMatch(this.store.state()?.matches ?? []);

    if (latest?.isFinished && this.reopenLeft(latest) > 0 && !this.isRepeatedTap()) {
      this.undoGoal(latest.id);
    }
  }

  private undoGoal(matchId: string): void {
    this.record({ type: 'undoGoal', matchId });
    const match = this.match();

    if (match) {
      this.extension.set({ matchId: match.id, endsAtMs: this.elapsed(match) + GRACE_MS });
    }
  }

  cancelStart(): void {
    const match = this.match();

    if (match && !this.isRepeatedTap()) {
      this.record({ type: 'cancelMatch', matchId: match.id });
    }
  }

  finish(): void {
    const match = this.match();

    if (match && this.phase(match) === 'grace' && !this.isRepeatedTap()) {
      this.finishByTime(match);
    }
  }

  move(memberId: string, teamId: string): void {
    this.record({ type: 'movePlayer', memberId, teamId });
  }

  handOver(memberId: string): void {
    this.record({ type: 'handOver', memberId });
  }

  tick(): void {
    const match = this.match();

    if (!this.isMine() || !match || this.elapsed(match) < regularTimeMs(match)) {
      return;
    }

    if (this.alarmedMatchId !== match.id) {
      this.alarmedMatchId = match.id;
      this.alarm();
    }

    if (this.phase(match) === 'grace' && this.graceLeft(match) === 0) {
      this.finishByTime(match);
    }
  }

  private graceEnd(match: Match): number {
    const extension = this.extension();
    const extendedEnd = extension?.matchId === match.id ? extension.endsAtMs : 0;

    return Math.max(regularTimeMs(match) + GRACE_MS, extendedEnd);
  }

  private finishByTime(match: Match): void {
    this.record({ type: 'finishByTime', matchId: match.id, elapsedMs: Math.floor(this.elapsed(match)) });
  }

  private record(action: NewAction): void {
    this.store.record({ ...action, id: crypto.randomUUID() } as RecorderAction);
  }

  private isRepeatedTap(): boolean {
    const now = performance.now();
    const isRepeated = now - this.lastTapAt < REPEATED_TAP_MS;

    if (!isRepeated) {
      this.lastTapAt = now;
    }

    return isRepeated;
  }
}
