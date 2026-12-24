import { Match } from '../core/models';
import { createGame, createMatch } from '../../testing/evening';
import { canMove, finishByTime, nextPair, scoreGoal, undoGoal } from './match-rules';

const MINUTE = 60_000;
const teams = createGame().teams;

const played = (number: number, first: string, second: string, winner: string | null): Match =>
  createMatch({ id: `${number}`, number, firstTeamId: first, secondTeamId: second, isFinished: true, winnerTeamId: winner });

describe('match rules', () => {
  it('finishes after the second goal of one team', () => {
    const tied = scoreGoal(scoreGoal(createMatch(), 'a1', 1000), 'b1', 2000);
    const finished = scoreGoal(tied, 'a2', 3000);

    expect(tied.isFinished).toBe(false);
    expect(finished).toMatchObject({ isFinished: true, firstScore: 2, secondScore: 1, durationMs: 3000, winnerTeamId: 'a' });
  });

  it('finishes by time and keeps seven minutes', () => {
    expect(finishByTime(createMatch(), 7 * MINUTE - 1).isFinished).toBe(false);
    expect(finishByTime(createMatch(), 8 * MINUTE)).toMatchObject({
      isFinished: true,
      durationMs: 7 * MINUTE,
      winnerTeamId: null
    });
  });

  it('continues a tied opening match until the next goal', () => {
    const opening = createMatch({ number: 1 });

    expect(finishByTime(opening, 8 * MINUTE).isFinished).toBe(false);
    expect(scoreGoal(opening, 'b2', 8 * MINUTE)).toMatchObject({
      isFinished: true,
      durationMs: 8 * MINUTE,
      winnerTeamId: 'b'
    });
  });

  it('rejects a goal after regular time, from a stranger and out of order', () => {
    const match = scoreGoal(createMatch(), 'a1', 2000);

    expect(scoreGoal(match, 'b1', 7 * MINUTE)).toBe(match);
    expect(scoreGoal(match, 'c1', 3000)).toBe(match);
    expect(scoreGoal(match, 'b1', 2000)).toBe(match);
  });

  it('reopens a match when the deciding goal is undone', () => {
    const finished = scoreGoal(scoreGoal(createMatch(), 'a1', 1000), 'a1', 2000);

    expect(undoGoal(finished)).toMatchObject({ isFinished: false, firstScore: 1, durationMs: null, winnerTeamId: null });
  });

  it('keeps a match finished by time when an earlier goal is undone', () => {
    const finished = finishByTime(scoreGoal(createMatch(), 'a1', 1000), 7 * MINUTE);

    expect(undoGoal(finished)).toMatchObject({ isFinished: true, firstScore: 0, winnerTeamId: null });
  });

  it('reopens an opening match that becomes tied', () => {
    const finished = finishByTime(scoreGoal(createMatch({ number: 1 }), 'a1', 1000), 7 * MINUTE);

    expect(undoGoal(finished).isFinished).toBe(false);
  });

  it('allows a swap and a newcomer but not an uneven move', () => {
    const lineups = (...sizes: number[]) =>
      sizes.map((size, index) => ({
        id: `t${index}`,
        number: index + 1,
        memberIds: Array.from({ length: size }, (_, player) => `${index}-${player}`)
      }));

    expect(canMove(lineups(5, 5), '0-0', 't1')).toBe(true);
    expect(canMove(lineups(4, 6), '0-0', 't1')).toBe(false);
    expect(canMove(lineups(4, 6), '1-0', 't0')).toBe(true);
    expect(canMove(lineups(1, 1), '0-0', 't1')).toBe(false);
    expect(canMove(lineups(5, 9), 'newcomer', 't1')).toBe(true);
  });

  it('chooses the next pair', () => {
    expect(nextPair(teams, [])).toEqual({ firstTeamId: 'a', secondTeamId: 'b' });
    expect(nextPair(teams, [played(1, 'a', 'b', 'b')])).toEqual({ firstTeamId: 'b', secondTeamId: 'c' });
    expect(nextPair(teams, [played(1, 'a', 'b', 'b'), played(2, 'b', 'c', null)])).toEqual({
      firstTeamId: 'c',
      secondTeamId: 'a'
    });
    expect(nextPair(teams, [played(1, 'a', 'b', null)])).toBeNull();
    expect(nextPair(teams, [createMatch()])).toBeNull();
  });
});
