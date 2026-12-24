import { LONG_FORMAT, createMatch } from '../../testing/evening';
import { MatchDraft, draftOf, findProblem, reportOf } from './match-draft';

const finished = createMatch({
  goals: [{ memberId: 'a1', elapsedMs: 185_700 }],
  firstScore: 1,
  isFinished: true,
  durationMs: 420_000
});
const change = (changes: Partial<MatchDraft>): MatchDraft => ({ ...draftOf(finished), ...changes });

describe('match draft', () => {
  it('keeps exact times that were not edited', () => {
    expect(reportOf(draftOf(finished))).toEqual({
      firstLineup: ['a1', 'a2'],
      secondLineup: ['b1', 'b2'],
      goals: [{ memberId: 'a1', elapsedMs: 185_700 }],
      durationMs: 420_000,
      benchMemberIds: [],
      substitutions: []
    });
  });

  it('keeps unknown time unknown', () => {
    const report = reportOf(change({ duration: '', goals: [{ id: '1', memberId: 'b1', time: '', savedMs: null }] }));

    expect(report.durationMs).toBeNull();
    expect(report.goals[0]!.elapsedMs).toBeNull();
  });

  it('places a goal of the last second inside the match', () => {
    const draft = change({ duration: '3:05' });

    expect(findProblem(draft)).toBeNull();
    expect(reportOf(draft).goals[0]!.elapsedMs).toBe(185_000);
  });

  it('follows the format of the match', () => {
    const goals = ['a1', 'a1', 'a1'].map((memberId, index) => ({ id: `${index}`, memberId, time: '', savedMs: null }));

    expect(findProblem(change({ goals, format: LONG_FORMAT, duration: '55:00' }))).toBeNull();
    expect(findProblem(change({ goals }))).toContain('до 2 голів');
    expect(findProblem(change({ duration: '7:01' }))).toBe('Матч триває не довше за 7 хв.');
  });

  it('checks the bench and substitutions', () => {
    const swap = { id: '1', outMemberId: 'a1', inMemberId: 'a2', time: '4:00', savedMs: null };
    const back = { ...swap, id: '2', outMemberId: 'a2', inMemberId: 'a1' };
    const bench = { fieldLimit: 1, benchMemberIds: ['a2', 'b2'] };

    expect(findProblem(change({ fieldLimit: 1 }))).toContain('починав на лавці');
    expect(findProblem(change({ ...bench, substitutions: [swap] }))).toBeNull();
    expect(findProblem(change({ ...bench, substitutions: [back] }))).toContain('Перевір заміни');
    expect(findProblem(change({ ...bench, substitutions: [{ ...swap, inMemberId: 'b2' }] }))).toContain('Перевір заміни');
    expect(findProblem(change({ ...bench, substitutions: [{ ...swap, time: '' }] }))).toContain('Час заміни');
    expect(findProblem(change({ ...bench, substitutions: [{ ...swap, time: '7:30' }] }))).toContain('пізніше');
    expect(findProblem(change({ ...bench, benchMemberIds: ['a1', 'b2'] }))).toContain('увесь матч');
    expect(reportOf(change({ ...bench, substitutions: [swap, back] })).substitutions.map(item => item.elapsedMs)).toEqual([
      240_000, 240_001
    ]);
  });

  it('lets an old match keep its whole lineup on the field', () => {
    const old = createMatch({ ...finished, format: { ...LONG_FORMAT, playersOnField: 1 } });

    expect(findProblem(draftOf(old))).toBeNull();
  });

  it.each([
    ['removed scorer', change({ firstLineup: ['a2'] })],
    ['empty team', change({ secondLineup: [] })],
    ['drawn opening match', change({ mustHaveWinner: true, goals: [] })],
    ['wrong duration', change({ duration: '7 хв' })],
    ['too long match', change({ duration: '7:01' })],
    ['goal after the end', change({ duration: '3:00' })]
  ])('finds a problem: %s', (_, draft) => {
    expect(findProblem(draft)).not.toBeNull();
  });
});
