import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Api, NoConnectionError } from '../core/api';
import { GroupStatistics, GroupSummary, PlayerRow } from '../core/models';
import { FORMAT } from '../../testing/evening';
import { StatisticsScreen } from './statistics-screen';

const group: GroupSummary = { id: 'group', name: 'Футзал', isOrganizer: false, format: FORMAT, teamCount: 3 };

const player = (memberId: string, displayName: string, changes: Partial<PlayerRow> = {}): PlayerRow => ({
  memberId,
  displayName,
  gamesAttended: 2,
  matches: 10,
  wins: 4,
  goals: 5,
  knownPlayTimeMs: 65 * 60_000,
  matchesWithUnknownTime: 0,
  longestStreak: 3,
  ...changes
});

const createStatistics = (changes: Partial<GroupStatistics> = {}): GroupStatistics => ({
  memberId: 'me',
  month: null,
  months: ['2027-01', '2026-12'],
  players: [player('a', 'Андрій Тестовий'), player('b', 'Богдан Вигаданий'), player('me', 'Яна Приклад')],
  scorers: [
    { place: 1, memberId: 'a', value: 7 },
    { place: 1, memberId: 'me', value: 7 },
    { place: 3, memberId: 'b', value: 2 }
  ],
  winners: [{ place: 1, memberId: 'b', value: 4 }],
  streaks: [],
  minPairMatches: 10,
  pairs: [
    { place: 1, firstMemberId: 'b', secondMemberId: 'a', matches: 12, wins: 9 },
    { place: 2, firstMemberId: 'me', secondMemberId: 'a', matches: 10, wins: 5 }
  ],
  ...changes
});

describe('StatisticsScreen', () => {
  let fixture: ComponentFixture<StatisticsScreen>;
  let getStatistics: ReturnType<typeof vi.fn<Api['getStatistics']>>;

  const page = (): HTMLElement => fixture.nativeElement as HTMLElement;
  const text = (): string => page().textContent.replace(/\s+/g, ' ');
  const rows = (): string[] =>
    [...page().querySelectorAll('.ranking li')].map(row =>
      [...row.querySelectorAll('.place, .name, strong, small')].map(part => part.textContent.trim()).join(' ')
    );
  const press = async (name: string): Promise<void> => {
    [...page().querySelectorAll('button')].find(button => button.textContent.trim() === name)!.click();
    await fixture.whenStable();
  };
  const choose = (month: string): void => {
    const select = page().querySelector('select')!;
    select.value = month;
    select.dispatchEvent(new Event('change'));
  };
  const open = async (answer: () => Promise<GroupStatistics>): Promise<void> => {
    getStatistics = vi.fn<Api['getStatistics']>(answer);
    TestBed.configureTestingModule({ providers: [{ provide: Api, useValue: { getStatistics } }] });
    fixture = TestBed.createComponent(StatisticsScreen);
    fixture.componentRef.setInput('group', group);
    await fixture.whenStable();
  };

  it('shows own numbers first', async () => {
    await open(async () => createStatistics());

    expect(page().querySelector('h1')!.textContent).toBe('Яна Приклад');
    expect(text()).toContain('Перемоги 4 40% матчів');
    expect(text()).toContain('Голи 5 0,5 за матч');
    expect(text()).toContain('1 год 5 хв');
    expect(text()).not.toContain('без записаного часу');
  });

  it('does not divide by zero for a player without matches', async () => {
    await open(async () =>
      createStatistics({ players: [player('me', 'Яна', { matches: 0, wins: 0, goals: 0, matchesWithUnknownTime: 0 })] })
    );

    expect(text()).not.toMatch(/NaN|Infinity/);
  });

  it('tells how many matches have no time', async () => {
    await open(async () => createStatistics({ players: [player('me', 'Яна', { matchesWithUnknownTime: 2 })] }));

    expect(text()).toContain('Матчів без записаного часу: 2');
  });

  it('shows shared places and marks the current player', async () => {
    await open(async () => createStatistics());
    await press('Рейтинги');

    expect(rows()).toEqual(['1 Андрій Т. 7 0,5 за матч', '1 Яна П. 7 0,5 за матч', '3 Богдан В. 2 0,5 за матч']);
    expect(page().querySelector('.mine .name')!.textContent).toBe('Яна П.');

    await press('Перемоги');
    expect(rows()).toEqual(['1 Богдан В. 4 40% матчів']);

    await press('Серія');
    expect(rows()).toEqual([]);
    expect(text()).toContain('ще нічого показати');
  });

  it('shows all pairs or only own ones', async () => {
    await open(async () => createStatistics());
    await press("Зв'язки");

    expect(text()).toContain('щонайменше 10 матчів');
    expect(rows()).toEqual(['1 Андрій Т. і Богдан В. 75% 9 з 12', '2 Андрій Т. і Яна П. 50% 5 з 10']);

    await press('Мої');
    expect(rows()).toEqual(['2 Андрій Т. і Яна П. 50% 5 з 10']);
  });

  it('ignores a late answer for the previous period', async () => {
    const answers = new Map<string | null, (value: GroupStatistics) => void>();
    await open(async () => createStatistics());
    getStatistics.mockImplementation((_, month) => new Promise(resolve => answers.set(month, resolve)));

    choose('2026-12');
    choose('2027-01');
    answers.get('2027-01')!(createStatistics({ players: [player('me', 'Січень')] }));
    answers.get('2026-12')!(createStatistics({ players: [player('me', 'Грудень')] }));
    await fixture.whenStable();

    expect(getStatistics.mock.calls).toEqual([['group', null], ['group', '2026-12'], ['group', '2027-01']]);
    expect(page().querySelector('h1')!.textContent).toBe('Січень');
    expect(page().querySelector('select')!.value).toBe('2027-01');
  });

  it('offers to repeat after a failure and keeps the chosen month', async () => {
    await open(async () => createStatistics());
    getStatistics.mockRejectedValueOnce(new NoConnectionError());
    choose('2026-12');
    await fixture.whenStable();

    expect(text()).toContain('Немає інтернету');
    await press('Спробувати ще раз');

    expect(getStatistics).toHaveBeenLastCalledWith('group', '2026-12');
    expect(page().querySelector('[role=alert]')).toBeNull();
    expect(page().querySelector('select')!.value).toBe('2026-12');
  });
});
