import {
  formatAverage,
  formatElapsed,
  formatMonth,
  formatPlayTime,
  formatShare,
  parseElapsed,
  plural,
  shortNames,
  sortByName
} from './format';

const member = (id: string, name: string) => ({ id, name, willCome: null, hasAttended: false, canRecord: false });

describe('format', () => {
  it('shortens names and keeps similar ones distinct', () => {
    const names = shortNames([
      member('1', 'Андрій Тестовий'),
      member('2', 'Богдан Коваль'),
      member('3', 'Богдан Кравець')
    ]);

    expect([...names.values()]).toEqual(['Андрій Т.', 'Богдан Коваль', 'Богдан Кравець']);
  });

  it('sorts names by the Ukrainian alphabet', () => {
    const sorted = sortByName([member('1', 'Іван'), member('2', 'Євген'), member('3', 'Андрій'), member('4', 'Яна')]);

    expect(sorted.map(({ name }) => name)).toEqual(['Андрій', 'Євген', 'Іван', 'Яна']);
  });

  it('formats and reads match time', () => {
    expect(formatElapsed(65_999)).toBe('1:05');
    expect(parseElapsed('1:05')).toBe(65_000);
    expect(parseElapsed('1:5')).toBeNull();
    expect(parseElapsed('1:75')).toBeNull();
  });

  it('formats statistics', () => {
    expect([formatMonth('2027-01'), formatMonth('2026-12')]).toEqual(['Січень 2027', 'Грудень 2026']);
    expect([0, 59_999, 45 * 60_000, 3_600_000, 80 * 60_000].map(formatPlayTime)).toEqual([
      '0 хв', '0 хв', '45 хв', '1 год 0 хв', '1 год 20 хв'
    ]);
    expect([formatShare(1, 3), formatShare(2, 3), formatShare(0, 4)]).toEqual(['33%', '67%', '0%']);
    expect([formatAverage(3, 4), formatAverage(2, 1)]).toEqual(['0,8', '2,0']);
  });

  it('chooses Ukrainian plural forms', () => {
    expect([1, 2, 5, 11, 12, 21, 22].map(count => plural(count, 'дія', 'дії', 'дій'))).toEqual([
      '1 дія', '2 дії', '5 дій', '11 дій', '12 дій', '21 дія', '22 дії'
    ]);
  });
});
