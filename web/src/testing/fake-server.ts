import { Api, ApiError, NoConnectionError } from '../app/core/api';
import { ActionResult, ActionsResponse, GameState, RecorderAction } from '../app/core/models';
import { applyAction } from '../app/game/apply-action';

type Fault = 'noRequest' | 'noResponse' | ApiError;

export class FakeServer {
  readonly received: string[] = [];
  readonly batches: number[] = [];
  fault: Fault | null = null;
  activeSessionId: string | null;
  rejects = new Map<string, string>();

  private readonly results = new Map<string, ActionResult>();

  constructor(public state: GameState) {
    this.activeSessionId = state.recording?.mySessionId ?? null;
  }

  get api(): Api {
    return {
      getGame: () => this.answer(() => this.current()),
      sendActions: (_: string, sessionId: string, actions: RecorderAction[]) =>
        this.answer(() => this.receive(sessionId, actions))
    } as unknown as Api;
  }

  private receive(sessionId: string, actions: RecorderAction[]): ActionsResponse {
    this.batches.push(actions.length);
    const results = actions.map(action => {
      this.received.push(action.id);
      const result = this.results.get(action.id) ?? this.apply(sessionId, action);
      this.results.set(action.id, result);

      return result;
    });

    return { results, state: this.current() };
  }

  private apply(sessionId: string, action: RecorderAction): ActionResult {
    const reason = this.rejects.get(action.type);

    if (sessionId !== this.activeSessionId) {
      return { id: action.id, outcome: 'late', reason: null };
    }

    if (reason) {
      return { id: action.id, outcome: 'rejected', reason };
    }

    this.state = applyAction(this.state, action);

    return { id: action.id, outcome: 'applied', reason: null };
  }

  private current(): GameState {
    return structuredClone({ ...this.state, serverTime: new Date(Date.now()).toISOString() });
  }

  private async answer<T>(respond: () => T): Promise<T> {
    await Promise.resolve();
    const { fault } = this;

    if (fault === 'noRequest') {
      throw new NoConnectionError();
    }

    if (fault instanceof ApiError) {
      throw fault;
    }

    const response = respond();

    if (fault === 'noResponse') {
      throw new NoConnectionError();
    }

    return response;
  }
}
