import { createMatch } from '../../testing/evening';
import { lastEvent, onBench, onField, suggestBench } from './substitutions';

const lineup = ['a1', 'a2', 'a3'];
const match = createMatch({
  firstLineup: lineup,
  benchMemberIds: ['a3'],
  substitutions: [{ outMemberId: 'a1', inMemberId: 'a3', elapsedMs: 2000 }]
});

describe('substitutions', () => {
  it('puts the new player in the place of the previous one', () => {
    expect(onField(lineup, match)).toEqual(['a3', 'a2']);
    expect(onBench(lineup, match)).toEqual(['a1']);
  });

  it('finds the last event', () => {
    expect(lastEvent(createMatch())).toBeNull();
    expect(lastEvent(match)?.substitution).toBe(match.substitutions[0]);
    expect(lastEvent({ ...match, goals: [{ memberId: 'a3', elapsedMs: 2000 }] })?.goal?.memberId).toBe('a3');
    expect(lastEvent({ ...match, goals: [{ memberId: 'a3', elapsedMs: null }] })).toBeNull();
  });

  it('suggests the bench from the end of the previous match', () => {
    const team = { id: 'a', number: 1, memberIds: lineup };

    expect(suggestBench(team, [], 3)).toEqual([]);
    expect(suggestBench(team, [], 2)).toEqual(['a3']);
    expect(suggestBench(team, [match], 2)).toEqual(['a1']);
  });
});
