import { computed, signal } from '@angular/core';
import { Match, RecorderAction } from '../core/models';
import { GameStore } from './game-store';
import { currentMatch, elapsedAt, lastLiveGoal, latestMatch, needsGoldenGoal, regularTimeMs } from './match-rules';
import { lastEvent } from './substitutions';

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

  readonly undoable = computed(() => {
    const match = this.match();
    const event = match && lastEvent(match);

    return event ? { matchId: match.id, ...event } : null;
  });

  constructor(
    private readonly store: GameStore,
    private readonly alarm: () => void
  ) {}

  elapsed(match: Match): number {
    return elapsedAt(match, match.pausedAt ? Date.parse(match.pausedAt) : this.store.serverNow());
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

  start(firstTeamId: string, secondTeamId: string, benchMemberIds: string[]): void {
    if (this.isRepeatedTap()) {
      return;
    }

    this.record({
      type: 'startMatch',
      matchId: crypto.randomUUID(),
      firstTeamId,
      secondTeamId,
      startedAt: new Date(this.store.serverNow()).toISOString(),
      benchMemberIds
    });
  }

  score(memberId: string): void {
    const match = this.match();

    if (!match || match.pausedAt || this.isRepeatedTap()) {
      return;
    }

    const elapsedMs =
      this.phase(match) === 'grace'
        ? regularTimeMs(match) - LATE_GOAL_BEFORE_END_MS
        : Math.floor(this.elapsed(match));
    this.record({
      type: 'scoreGoal',
      matchId: match.id,
      memberId,
      elapsedMs: Math.max(this.afterLastEvent(match), elapsedMs)
    });
  }

  substitute(outMemberId: string, inMemberId: string): boolean {
    const match = this.match();

    if (!match || this.phase(match) === 'grace' || this.isRepeatedTap()) {
      return false;
    }

    this.record({
      type: 'substitute',
      matchId: match.id,
      outMemberId,
      inMemberId,
      elapsedMs: Math.max(this.afterLastEvent(match), Math.floor(this.elapsed(match)))
    });

    return true;
  }

  pause(): void {
    const match = this.match();

    if (match?.startedAt && !match.pausedAt && this.phase(match) !== 'grace' && !this.isRepeatedTap()) {
      const clockStartedAt = Date.parse(match.startedAt) + match.pausedMs;
      this.record({
        type: 'pauseMatch',
        matchId: match.id,
        pausedAt: new Date(Math.max(clockStartedAt, this.store.serverNow())).toISOString()
      });
    }
  }

  resume(): void {
    const match = this.match();

    if (match?.pausedAt && !this.isRepeatedTap()) {
      this.record({
        type: 'resumeMatch',
        matchId: match.id,
        resumedAt: new Date(Math.max(Date.parse(match.pausedAt), this.store.serverNow())).toISOString()
      });
    }
  }

  reopenLeft(match: Match): number {
    const isDecidedByGoal = match.durationMs !== null && lastLiveGoal(match)?.elapsedMs === match.durationMs;

    return isDecidedByGoal ? Math.max(0, match.durationMs! + REOPEN_MS - this.elapsed(match)) : 0;
  }

  undo(): void {
    const event = this.undoable();

    if (!event || this.isRepeatedTap()) {
      return;
    }

    if (event.substitution) {
      this.record({ type: 'undoSubstitution', matchId: event.matchId });
    } else {
      this.undoGoal(event.matchId);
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

    if (match && !match.pausedAt && this.phase(match) === 'grace' && !this.isRepeatedTap()) {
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

    if (!this.isMine() || !match || match.pausedAt || this.elapsed(match) < regularTimeMs(match)) {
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

  private afterLastEvent(match: Match): number {
    return Math.max(-1, ...[...match.goals, ...match.substitutions].map(event => event.elapsedMs ?? -1)) + 1;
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
