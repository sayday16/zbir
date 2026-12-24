import { TestBed } from '@angular/core/testing';
import { ApiError } from '../core/api';
import { RecorderAction } from '../core/models';
import { PhoneStorage } from '../core/storage';
import { SESSION, createGame, createMatch } from '../../testing/evening';
import { FakeServer } from '../../testing/fake-server';
import { GameStore } from './game-store';

const goal = (id: string, elapsedMs: number): RecorderAction => ({
  type: 'scoreGoal',
  id,
  matchId: 'match',
  memberId: 'a1',
  elapsedMs
});

describe('GameStore', () => {
  let server: FakeServer;
  let storage: PhoneStorage;

  const openStore = (): GameStore => new GameStore('game', server.api, storage);
  const scoreOf = (store: GameStore): number | undefined => store.state()?.matches[0]?.firstScore;

  beforeEach(() => {
    localStorage.clear();
    storage = TestBed.inject(PhoneStorage);
    server = new FakeServer(createGame({ matches: [createMatch()] }));
  });

  it('shows an action at once and sends it', async () => {
    const store = openStore();
    await store.sync();

    store.record(goal('1', 1000));
    expect(scoreOf(store)).toBe(1);
    expect(store.pending()).toHaveLength(1);

    await store.sync();
    expect(store.pending()).toHaveLength(0);
    expect(scoreOf(store)).toBe(1);
    expect(store.connection()).toBe('online');
  });

  it('counts a goal once when the response is lost', async () => {
    const store = openStore();
    await store.sync();
    server.fault = 'noResponse';

    store.record(goal('1', 1000));
    await store.sync();
    expect(store.connection()).toBe('offline');
    expect(server.state.matches[0]!.firstScore).toBe(1);
    expect(scoreOf(store)).toBe(1);

    server.fault = null;
    await store.sync();
    expect(server.received).toEqual(['1', '1']);
    expect(server.state.matches[0]!.firstScore).toBe(1);
    expect(scoreOf(store)).toBe(1);
  });

  it('keeps offline actions after the application is closed', async () => {
    const store = openStore();
    await store.sync();
    server.fault = 'noRequest';
    store.record(goal('1', 1000));
    store.record(goal('2', 2000));
    await store.sync();

    const reopened = openStore();
    expect(scoreOf(reopened)).toBe(2);
    expect(reopened.state()?.matches[0]?.isFinished).toBe(true);

    server.fault = null;
    await reopened.sync();
    expect(server.received).toEqual(['1', '2']);
    expect(server.state.matches[0]).toMatchObject({ firstScore: 2, isFinished: true });
    expect(openStore().pending()).toHaveLength(0);
  });

  it('reports late actions and does not count them', async () => {
    const store = openStore();
    await store.sync();
    server.fault = 'noRequest';
    store.record(goal('1', 1000));
    await store.sync();
    server.fault = null;
    server.activeSessionId = 'session-2';
    server.state = { ...server.state, recording: { ...server.state.recording!, memberId: 'c2', mySessionId: null } };

    await store.sync();

    expect(scoreOf(store)).toBe(0);
    expect(store.unapplied()).toMatchObject([{ outcome: 'late', action: { id: '1' } }]);
    expect(store.record(goal('2', 2000))).toBe(false);
    expect(openStore().unapplied()).toHaveLength(1);
  });

  it('does not report a match closed by time from the old phone', async () => {
    const store = openStore();
    await store.sync();
    server.fault = 'noRequest';
    store.record({ type: 'finishByTime', id: '1', matchId: 'match', elapsedMs: 420_000 });
    await store.sync();
    server.fault = null;
    server.activeSessionId = 'session-2';
    await store.sync();

    expect(store.unapplied()).toEqual([]);
    expect(store.pending()).toEqual([]);
    expect(store.state()!.matches[0]!.isFinished).toBe(false);
  });

  it('reports a rejected action with its reason', async () => {
    const store = openStore();
    await store.sync();
    server.rejects.set('scoreGoal', 'rule_violation');

    store.record(goal('1', 1000));
    await store.sync();

    expect(scoreOf(store)).toBe(0);
    expect(store.unapplied()).toMatchObject([{ outcome: 'rejected', reason: 'rule_violation' }]);
  });

  it('sends no more than a hundred actions at once', async () => {
    const store = openStore();
    await store.sync();
    server.fault = 'noRequest';

    for (let index = 0; index < 120; index++) {
      store.record({ type: 'movePlayer', id: `${index}`, memberId: 'a1', teamId: index % 2 ? 'a' : 'b' });
    }

    await store.sync();
    server.fault = null;
    await store.sync();

    expect(server.batches).toEqual([100, 20]);
    expect(new Set(server.received).size).toBe(120);
  });

  it('keeps actions when the sign-in expires or the server refuses them', async () => {
    const store = openStore();
    await store.sync();

    server.fault = new ApiError(401, null);
    store.record(goal('1', 1000));
    await store.sync();
    expect(store.connection()).toBe('signedOut');

    server.fault = new ApiError(400, null);
    await store.sync();
    expect(store.connection()).toBe('refused');
    expect(store.pending()).toHaveLength(1);
  });

  it('sends saved actions before another change', async () => {
    const store = openStore();
    await store.sync();
    server.fault = 'noRequest';
    store.record(goal('1', 1000));
    await store.sync();
    const request = vi.fn(async () => server.state);

    await expect(store.change(request)).rejects.toMatchObject({ code: 'actions_not_sent' });
    expect(request).not.toHaveBeenCalled();

    server.fault = null;
    await store.change(request);
    expect(server.received).toEqual(['1']);
    expect(request).toHaveBeenCalledOnce();
  });

  it('keeps the session of every action', async () => {
    const store = openStore();
    await store.sync();
    server.fault = 'noRequest';
    store.record(goal('1', 1000));
    await store.sync();

    expect(store.pending()[0]?.sessionId).toBe(SESSION);
  });
});
