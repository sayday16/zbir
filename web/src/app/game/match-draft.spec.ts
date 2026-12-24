import { createMatch } from '../../testing/evening';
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
      durationMs: 420_000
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

  it.each([
    ['removed scorer', change({ firstLineup: ['a2'] })],
    ['empty team', change({ secondLineup: [] })],
    ['drawn opening match', change({ number: 1, goals: [] })],
    ['wrong duration', change({ duration: '7 хв' })],
    ['too long match', change({ duration: '7:01' })],
    ['goal after the end', change({ duration: '3:00' })]
  ])('finds a problem: %s', (_, draft) => {
    expect(findProblem(draft)).not.toBeNull();
  });
});
