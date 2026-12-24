import { TestBed } from '@angular/core/testing';
import { Api } from '../core/api';
import { createGame, createMatch } from '../../testing/evening';
import { FakeServer } from '../../testing/fake-server';
import { GameStores } from './game-stores';

describe('GameStores', () => {
  let server: FakeServer;

  beforeEach(() => {
    vi.useFakeTimers();
    localStorage.clear();
    server = new FakeServer(createGame({ matches: [createMatch()] }));
    TestBed.configureTestingModule({ providers: [{ provide: Api, useFactory: () => server.api }] });
  });

  afterEach(() => vi.useRealTimers());

  it('refreshes an open game rarely and retries saved actions soon', async () => {
    const store = TestBed.inject(GameStores).open('game');
    await vi.advanceTimersByTimeAsync(0);
    const sync = vi.spyOn(store, 'sync');

    await vi.advanceTimersByTimeAsync(14_999);
    expect(sync).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(1);
    expect(sync).toHaveBeenCalledOnce();

    server.fault = 'noRequest';
    store.record({ type: 'scoreGoal', id: '1', matchId: 'match', memberId: 'a1', elapsedMs: 1000 });
    await vi.advanceTimersByTimeAsync(0);
    server.fault = null;
    await vi.advanceTimersByTimeAsync(5000);
    expect(server.received).toEqual(['1']);
    expect(store.pending()).toHaveLength(0);
  });

  it('sends actions of a closed game after the application starts', async () => {
    const store = TestBed.inject(GameStores).open('game');
    await vi.advanceTimersByTimeAsync(0);
    server.fault = 'noRequest';
    store.record({ type: 'undoGoal', id: '1', matchId: 'match' });
    await vi.advanceTimersByTimeAsync(0);
    server.fault = null;

    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ providers: [{ provide: Api, useFactory: () => server.api }] });
    expect(TestBed.inject(GameStores).findUnfinishedGameId()).toBe('game');
    await vi.advanceTimersByTimeAsync(0);
    expect(server.received).toContain('1');
  });
});
