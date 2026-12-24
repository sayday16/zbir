import { computed, signal } from '@angular/core';
import { Api, ApiError } from '../core/api';
import { ActionResult, GameState, RecorderAction } from '../core/models';
import { PhoneStorage } from '../core/storage';
import { applyAction } from './apply-action';
import { ServerClock } from './server-clock';

export const GAME_KEY = 'game:';

const MAX_ACTIONS = 100;

export type Connection = 'loading' | 'online' | 'offline' | 'signedOut' | 'refused';

export interface PendingAction {
  sessionId: string;
  action: RecorderAction;
}

export interface UnappliedAction {
  action: RecorderAction;
  outcome: 'rejected' | 'late';
  reason: string | null;
}

interface SavedGame {
  state: GameState;
  pending: PendingAction[];
  unapplied: UnappliedAction[];
  clockOffsetMs: number;
}

export class GameStore {
  private readonly key: string;
  private readonly clock: ServerClock;
  private readonly confirmed = signal<GameState | null>(null);
  private readonly queue = signal<PendingAction[]>([]);
  private readonly refusals = signal<UnappliedAction[]>([]);
  private readonly status = signal<Connection>('loading');
  private lastTask: Promise<unknown> = Promise.resolve();
  private syncing: Promise<void> | null = null;

  readonly connection = this.status.asReadonly();
  readonly pending = this.queue.asReadonly();
  readonly unapplied = this.refusals.asReadonly();
  readonly refusalCode = signal<string | null>(null);

  readonly state = computed(() => {
    const confirmed = this.confirmed();

    if (!confirmed) {
      return null;
    }

    const sessionId = confirmed.recording?.mySessionId;

    return this.queue()
      .filter(item => item.sessionId === sessionId)
      .reduce((state, item) => applyAction(state, item.action), confirmed);
  });

  constructor(
    readonly gameId: string,
    private readonly api: Api,
    private readonly storage: PhoneStorage
  ) {
    this.key = GAME_KEY + gameId;
    const saved = storage.read<SavedGame>(this.key);
    this.clock = new ServerClock(saved?.clockOffsetMs);

    if (saved) {
      this.confirmed.set(isCurrentVersion(saved.state) ? saved.state : null);
      this.queue.set(saved.pending);
      this.refusals.set(saved.unapplied);
    }
  }

  serverNow(): number {
    return Date.now() + this.clock.offset;
  }

  record(action: RecorderAction): boolean {
    const sessionId = this.state()?.recording?.mySessionId;

    if (!sessionId) {
      return false;
    }

    this.queue.update(pending => [...pending, { sessionId, action }]);
    this.save();
    void this.sync();

    return true;
  }

  sync(): Promise<void> {
    this.syncing ??= this.enqueue(() => this.exchange()).finally(() => (this.syncing = null));

    return this.syncing;
  }

  change(request: () => Promise<GameState>): Promise<void> {
    return this.enqueue(async () => {
      if (this.queue().length > 0) {
        await this.exchange();
      }

      if (this.queue().length > 0) {
        throw new ApiError(0, 'actions_not_sent');
      }

      await this.load(request);
    });
  }

  dismissUnapplied(): void {
    this.refusals.set([]);
    this.save();
  }

  discardPending(): void {
    this.queue.set([]);
    this.refusalCode.set(null);
    this.save();
    void this.sync();
  }

  private enqueue<T>(task: () => Promise<T>): Promise<T> {
    const result = this.lastTask.then(task);
    this.lastTask = result.catch(() => undefined);

    return result;
  }

  private async exchange(): Promise<void> {
    try {
      do {
        await this.exchangeOnce();
      } while (this.queue().length > 0);
      this.refusalCode.set(null);
      this.status.set('online');
    } catch (error) {
      this.fail(error);
    }
  }

  private async exchangeOnce(): Promise<void> {
    const [first] = this.queue();

    if (!first) {
      await this.load(() => this.api.getGame(this.gameId));
      return;
    }

    const end = this.queue().findIndex(item => item.sessionId !== first.sessionId);
    const batch = this.queue().slice(0, Math.min(end === -1 ? MAX_ACTIONS : end, MAX_ACTIONS));
    let results: ActionResult[] = [];
    await this.load(async () => {
      const response = await this.api.sendActions(
        this.gameId,
        first.sessionId,
        batch.map(item => item.action)
      );
      results = response.results;

      return response.state;
    }, () => this.settle(results));
  }

  private async load(request: () => Promise<GameState>, settle: () => void = () => undefined): Promise<void> {
    const sentAt = Date.now();
    const state = await request();
    this.clock.adjust(state.serverTime, sentAt, Date.now());
    settle();
    this.confirmed.set(state);
    this.save();
  }

  private settle(results: ActionResult[]): void {
    const outcomes = new Map(results.map(result => [result.id, result]));
    const refused = this.queue().flatMap(({ action }) => {
      const result = outcomes.get(action.id);

      return result && result.outcome !== 'applied' && !isLateFinish(action, result)
        ? [{ action, outcome: result.outcome, reason: result.reason }]
        : [];
    });
    this.queue.update(pending => pending.filter(item => !outcomes.has(item.action.id)));
    this.refusals.update(unapplied => [...unapplied, ...refused]);
  }

  private fail(error: unknown): void {
    if (!(error instanceof ApiError) || error.isTemporary) {
      this.status.set('offline');
    } else if (error.status === 401) {
      this.status.set('signedOut');
    } else {
      this.status.set('refused');
      this.refusalCode.set(error.code ?? `${error.status}`);
    }
  }

  private save(): void {
    const state = this.confirmed();

    if (state) {
      this.storage.write(this.key, {
        state,
        pending: this.queue(),
        unapplied: this.refusals(),
        clockOffsetMs: this.clock.offset
      } satisfies SavedGame);
    }
  }
}

function isLateFinish(action: RecorderAction, { outcome }: ActionResult): boolean {
  return outcome === 'late' && action.type === 'finishByTime';
}

function isCurrentVersion(state: GameState): boolean {
  return !!state.format && state.matches.every(match => match.format && match.guestMemberIds);
}
