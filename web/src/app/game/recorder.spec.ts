import { TestBed } from '@angular/core/testing';
import { PhoneStorage } from '../core/storage';
import { FORMAT, LONG_FORMAT, START, createGame, createMatch } from '../../testing/evening';
import { FakeServer } from '../../testing/fake-server';
import { GameStore } from './game-store';
import { GRACE_MS, REOPEN_MS, Recorder } from './recorder';
import { regularTimeMs } from './match-rules';

const REGULAR_TIME_MS = regularTimeMs(createMatch());

describe('Recorder', () => {
  let server: FakeServer;
  let store: GameStore;
  let recorder: Recorder;
  const alarm = vi.fn();

  const open = async (number: number): Promise<void> => {
    server = new FakeServer(createGame({ matches: [createMatch({ number })] }));
    store = new GameStore('game', server.api, TestBed.inject(PhoneStorage));
    recorder = new Recorder(store, alarm);
    await store.sync();
  };
  const goTo = (elapsedMs: number): void => {
    vi.advanceTimersByTime(START + elapsedMs - Date.now());
    recorder.tick();
  };
  const match = () => store.state()!.matches.at(-1)!;

  beforeEach(() => {
    vi.useFakeTimers({ now: START, toFake: ['Date', 'performance'] });
    localStorage.clear();
    alarm.mockClear();
  });

  afterEach(() => vi.useRealTimers());

  it('counts one goal for a repeated tap', async () => {
    await open(2);
    goTo(1000);
    recorder.score('a1');
    goTo(1300);
    recorder.score('a1');
    expect(match().firstScore).toBe(1);

    goTo(3000);
    recorder.score('a1');
    expect(match()).toMatchObject({ firstScore: 2, isFinished: true, durationMs: 3000 });
  });

  it('closes a match fifteen seconds after regular time', async () => {
    await open(2);
    goTo(REGULAR_TIME_MS - 1);
    expect(alarm).not.toHaveBeenCalled();
    goTo(REGULAR_TIME_MS);
    goTo(REGULAR_TIME_MS + GRACE_MS - 1);
    expect(alarm).toHaveBeenCalledOnce();
    expect(match().isFinished).toBe(false);

    goTo(REGULAR_TIME_MS + GRACE_MS);
    expect(match()).toMatchObject({ isFinished: true, durationMs: REGULAR_TIME_MS });
    await store.sync();
    expect(store.unapplied()).toEqual([]);
  });

  it('records a goal scored before the whistle', async () => {
    await open(2);
    goTo(REGULAR_TIME_MS + 4000);
    recorder.score('b1');

    expect(match().goals[0]!.elapsedMs).toBeLessThan(REGULAR_TIME_MS);
    expect(match().isFinished).toBe(false);
    goTo(REGULAR_TIME_MS + 6000);
    recorder.finish();
    expect(match()).toMatchObject({ isFinished: true, winnerTeamId: 'b' });
  });

  it('waits for the golden goal in a tied opening match', async () => {
    await open(1);
    goTo(REGULAR_TIME_MS + 60_000);
    expect(alarm).toHaveBeenCalledOnce();
    expect(match().isFinished).toBe(false);

    recorder.score('a2');
    expect(match()).toMatchObject({ isFinished: true, durationMs: REGULAR_TIME_MS + 60_000 });
  });

  it('gives time to correct a goal undone after regular time', async () => {
    await open(2);
    goTo(REGULAR_TIME_MS + 10_000);
    recorder.score('a1');
    goTo(REGULAR_TIME_MS + 14_000);
    recorder.undo();
    goTo(REGULAR_TIME_MS + GRACE_MS + 5000);
    expect(match().isFinished).toBe(false);

    recorder.score('a2');
    recorder.finish();
    goTo(REGULAR_TIME_MS + 14_000 + GRACE_MS);
    expect(match()).toMatchObject({ isFinished: true, firstScore: 1, goals: [{ memberId: 'a2' }] });
  });

  it('reopens a match decided by a mistaken goal only for a minute', async () => {
    await open(2);
    goTo(1000);
    recorder.score('a1');
    goTo(10_000);
    recorder.score('a1');
    goTo(10_000 + REOPEN_MS - 1000);
    recorder.reopen();
    expect(match()).toMatchObject({ isFinished: false, firstScore: 1 });

    goTo(80_000);
    recorder.score('a2');
    goTo(80_000 + REOPEN_MS);
    recorder.reopen();
    expect(match()).toMatchObject({ isFinished: true, firstScore: 2 });
    await store.sync();
    expect(store.unapplied()).toEqual([]);
  });

  it('does not return to an old match after a cancelled start', async () => {
    await open(2);
    goTo(1000);
    recorder.score('a1');
    goTo(2000);
    recorder.score('a1');
    goTo(3000);
    recorder.start('a', 'c', []);
    goTo(3000 + REOPEN_MS);
    recorder.cancelStart();
    goTo(5000 + REOPEN_MS);
    recorder.reopen();

    expect(match()).toMatchObject({ number: 2, isFinished: true, firstScore: 2 });
  });

  it('does not reopen a match finished by time', async () => {
    await open(2);
    goTo(1000);
    recorder.score('a1');
    goTo(REGULAR_TIME_MS + GRACE_MS);
    goTo(REGULAR_TIME_MS + GRACE_MS + 1000);
    recorder.reopen();

    expect(match()).toMatchObject({ isFinished: true, firstScore: 1 });
  });

  it('starts the next match offline and cancels a mistaken start', async () => {
    await open(2);
    server.fault = 'noRequest';
    goTo(1000);
    recorder.score('a1');
    goTo(2000);
    recorder.score('a2');
    expect(store.state()!.nextPair).toEqual({ firstTeamId: 'a', secondTeamId: 'c' });

    goTo(60_000);
    recorder.start('a', 'c', []);
    expect(match()).toMatchObject({ number: 3, isFinished: false, secondLineup: ['c1', 'c2'] });
    goTo(65_000);
    expect(recorder.elapsed(match())).toBe(5000);
    recorder.cancelStart();
    expect(match().number).toBe(2);

    server.fault = null;
    await store.sync();
    expect(server.state.matches).toHaveLength(1);
    expect(store.unapplied()).toEqual([]);
  });

  it('uses the format of a long game with two teams', async () => {
    await open(2);
    const { teams } = server.state;
    server.state = { ...server.state, matches: [], teams: teams.slice(0, 2), format: LONG_FORMAT };
    await store.sync();
    recorder.start('a', 'b', []);

    for (const minute of [5, 10, 15, 20, 25, 30]) {
      goTo(minute * 60_000);
      recorder.score(minute % 10 ? 'a1' : 'b1');
    }

    goTo(59 * 60_000);
    expect(recorder.phase(match())).toBe('regular');
    goTo(60 * 60_000 + GRACE_MS);
    expect(match()).toMatchObject({ isFinished: true, firstScore: 3, secondScore: 3, durationMs: 60 * 60_000 });
    expect(store.state()!.nextPair).toEqual({ firstTeamId: 'a', secondTeamId: 'b' });
    await store.sync();
    expect(store.unapplied()).toEqual([]);
  });

  it('records a substitution offline and undoes events from the last one', async () => {
    server = new FakeServer(createGame({ format: { ...FORMAT, playersOnField: 1 } }));
    store = new GameStore('game', server.api, TestBed.inject(PhoneStorage));
    recorder = new Recorder(store, alarm);
    await store.sync();
    server.fault = 'noRequest';
    recorder.start('a', 'b', ['a2', 'b2']);
    goTo(1000);
    recorder.score('a2');
    expect(match().goals).toHaveLength(0);
    goTo(2000);
    expect(recorder.substitute('a1', 'a2')).toBe(true);
    goTo(3000);
    recorder.score('a2');
    expect(match().firstScore).toBe(1);

    goTo(4000);
    recorder.undo();
    expect(recorder.undoable()?.substitution).toEqual({ outMemberId: 'a1', inMemberId: 'a2', elapsedMs: 2000 });
    goTo(5000);
    recorder.undo();
    expect(recorder.undoable()).toBeNull();

    server.fault = null;
    await store.sync();
    expect(server.state.matches[0]).toMatchObject({ substitutions: [], goals: [], benchMemberIds: ['a2', 'b2'] });
  });

  it('takes a guest for one match and removes the guest with undo', async () => {
    await open(2);
    server.fault = 'noRequest';
    goTo(1000);
    recorder.substitute('b1', 'c1');
    goTo(2000);
    recorder.score('c1');
    expect(match()).toMatchObject({ secondScore: 1, guestMemberIds: ['c1'], secondLineup: ['b1', 'b2', 'c1'] });
    expect(store.state()!.teams[2]!.memberIds).toEqual(['c1', 'c2']);

    goTo(3000);
    recorder.undo();
    goTo(4000);
    recorder.undo();
    expect(match()).toMatchObject({ guestMemberIds: [], benchMemberIds: [], secondLineup: ['b1', 'b2'] });
    goTo(5000);
    recorder.substitute('a1', 'b1');
    expect(match().substitutions).toEqual([]);

    server.fault = null;
    await store.sync();
    expect(store.state()!.matches[0]!.secondLineup).toEqual(['b1', 'b2']);
  });

  it('does not substitute when the time is over', async () => {
    await open(2);
    server.state = { ...server.state, matches: [createMatch({ benchMemberIds: ['a2'] })] };
    await store.sync();
    goTo(REGULAR_TIME_MS + 1000);

    expect(recorder.substitute('a1', 'a2')).toBe(false);
  });

  it('stops the clock and goals during a pause', async () => {
    await open(2);
    server.fault = 'noRequest';
    goTo(60_000);
    recorder.pause();
    goTo(REGULAR_TIME_MS + 60_000);
    recorder.score('a1');
    expect(match()).toMatchObject({ isFinished: false, goals: [] });
    expect(recorder.elapsed(match())).toBe(60_000);

    recorder.resume();
    goTo(REGULAR_TIME_MS + 70_000);
    recorder.score('a1');
    expect(match().goals[0]!.elapsedMs).toBe(70_000);
    goTo(2 * REGULAR_TIME_MS + GRACE_MS);
    expect(match()).toMatchObject({ isFinished: true, durationMs: REGULAR_TIME_MS, pausedMs: REGULAR_TIME_MS });

    server.fault = null;
    await store.sync();
    expect(store.unapplied()).toEqual([]);
  });

  it('lets a new recorder end the pause and does not pause when the time is over', async () => {
    await open(2);
    server.state = {
      ...server.state,
      matches: [createMatch({ pausedAt: new Date(START + 5000).toISOString() })]
    };
    await store.sync();
    goTo(20_000);
    recorder.resume();
    expect(recorder.elapsed(match())).toBe(5000);

    goTo(REGULAR_TIME_MS + 16_000);
    recorder.pause();
    expect(match().pausedAt).toBeNull();
  });

  it('changes the lineup only from the next match', async () => {
    await open(2);
    recorder.move('a2', 'c');

    expect(match().firstLineup).toEqual(['a1', 'a2']);
    expect(store.state()!.teams.map(team => team.memberIds)).toEqual([['a1'], ['b1', 'b2'], ['c1', 'c2', 'a2']]);
  });

  it('does not let a team lose all its players', async () => {
    await open(2);
    recorder.move('a1', 'b');
    recorder.move('a2', 'b');
    await store.sync();

    expect(store.state()!.teams.map(team => team.memberIds.length)).toEqual([1, 3, 2]);
  });

  it('stops recording after handing over', async () => {
    await open(2);
    recorder.handOver('c2');
    expect(recorder.isMine()).toBe(false);
    goTo(REGULAR_TIME_MS + GRACE_MS);
    expect(match().isFinished).toBe(false);
  });
});
