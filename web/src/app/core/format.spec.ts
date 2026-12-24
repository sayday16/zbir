import { formatElapsed, parseElapsed, plural, shortNames, sortByName } from './format';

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

  it('chooses Ukrainian plural forms', () => {
    expect([1, 2, 5, 11, 12, 21, 22].map(count => plural(count, 'дія', 'дії', 'дій'))).toEqual([
      '1 дія', '2 дії', '5 дій', '11 дій', '12 дій', '21 дія', '22 дії'
    ]);
  });
});
