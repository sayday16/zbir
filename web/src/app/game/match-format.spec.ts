import { FORMAT, LONG_FORMAT } from '../../testing/evening';
import { draftOfFormat, findFormatProblem, formatOf, formatText } from './match-format';

describe('match format', () => {
  it('keeps the format in the form', () => {
    expect(formatOf(draftOfFormat(FORMAT))).toEqual(FORMAT);
    expect(formatOf(draftOfFormat(LONG_FORMAT))).toEqual(LONG_FORMAT);
  });

  it('describes the format', () => {
    expect(formatText(FORMAT)).toBe('7 хв, до 2 голів, гравців на полі: 5');
    expect(formatText({ ...LONG_FORMAT, goalLimit: 1 })).toContain('до 1 гола');
    expect(formatText(LONG_FORMAT)).toContain('без ліміту голів');
  });

  it.each([{ minutes: '' }, { minutes: '0' }, { minutes: '121' }, { minutes: '7.5' }, { goalLimit: '21' }, { playersOnField: '12' }])(
    'rejects %o',
    changes => {
      expect(findFormatProblem({ ...draftOfFormat(FORMAT), ...changes })).not.toBeNull();
    }
  );

  it('ignores the goal field without a limit', () => {
    expect(findFormatProblem({ ...draftOfFormat(LONG_FORMAT), goalLimit: '' })).toBeNull();
  });
});
