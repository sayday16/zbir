import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Api, ApiError } from '../core/api';
import { GameState } from '../core/models';
import { GameContext } from '../game/game-context';
import { createGame, createMatch } from '../../testing/evening';
import { TeamsTab } from './teams-tab';

const PROPOSE = 'Запропонувати склади';

describe('TeamsTab', () => {
  let fixture: ComponentFixture<TeamsTab>;
  let context: GameContext;
  const proposeTeams = vi.fn<Api['proposeTeams']>();
  const setTeams = vi.fn<Api['setTeams']>();

  const page = (): HTMLElement => fixture.nativeElement as HTMLElement;
  const find = (name: string): HTMLButtonElement | undefined =>
    [...page().querySelectorAll('button')].find(button => button.textContent.trim() === name);
  const press = async (name: string): Promise<void> => {
    find(name)!.click();
    await fixture.whenStable();
  };
  const assign = async (id: string, team: number): Promise<void> => {
    const row = [...page().querySelectorAll('.people li')].find(item => item.textContent.includes(`Гравець ${id}`))!;
    row.querySelectorAll('button')[team - 1]!.click();
    await fixture.whenStable();
  };
  const teamOf = (id: string): string | undefined => {
    const row = [...page().querySelectorAll('.people li')].find(item => item.textContent.includes(`Гравець ${id}`))!;

    return row.querySelector('[aria-pressed="true"]')?.textContent.trim();
  };
  const open = async (changes: Partial<GameState> = {}): Promise<void> => {
    localStorage.clear();
    const base = createGame();
    const state = createGame({
      isOrganizer: true,
      teams: [],
      teamCount: 2,
      members: base.members.map(member => ({ ...member, willCome: member.id.startsWith('c') ? false : true })),
      ...changes
    });
    proposeTeams.mockReset();
    proposeTeams.mockResolvedValue({ lineups: [['a1', 'b2'], ['b1', 'a2']] });
    setTeams.mockReset();
    setTeams.mockResolvedValue(state);
    const api = {
      getGame: () => Promise.resolve(state),
      getChat: () => Promise.resolve({ peopleCount: null, joinedCount: 6 }),
      proposeTeams,
      setTeams
    } as unknown as Api;
    TestBed.configureTestingModule({ providers: [GameContext, { provide: Api, useValue: api }] });
    context = TestBed.inject(GameContext);
    context.open('game');
    await context.store().sync();
    fixture = TestBed.createComponent(TeamsTab);
    await fixture.whenStable();
  };

  it('fills the draft with proposed teams, which can be changed before saving', async () => {
    await open();
    await press('Скласти команди');
    await press(PROPOSE);
    expect([teamOf('a1'), teamOf('b2'), teamOf('b1'), teamOf('a2'), teamOf('c1')]).toEqual(['1', '1', '2', '2', undefined]);
    expect(setTeams).not.toHaveBeenCalled();

    await assign('a1', 2);
    await press('Зберегти склади');
    const lineups = setTeams.mock.calls[0]![1].map(lineup => [...lineup].sort());
    expect(lineups).toEqual([['b2'], ['a1', 'a2', 'b1']]);
  });

  it('sends players added by hand and the current draft', async () => {
    await open();
    await press('Скласти команди');
    await assign('c1', 2);
    await press(PROPOSE);
    expect(proposeTeams).toHaveBeenLastCalledWith('game', [[], ['c1']]);

    await press(PROPOSE);
    expect(proposeTeams).toHaveBeenLastCalledWith('game', [['a1', 'b2'], ['b1', 'a2']]);
  });

  it('does not treat lineups of the previous game as added by hand', async () => {
    await open({ previousLineups: [['a1', 'c1'], ['b1', 'c2']] });
    await press('Скласти команди');
    await press('Узяти склади минулої гри');
    await assign('c2', 1);
    await press(PROPOSE);

    expect(proposeTeams).toHaveBeenCalledExactlyOnceWith('game', [['c2'], []]);
  });

  it('is off when there are fewer players than teams', async () => {
    await open({ members: createGame().members.map(member => ({ ...member, willCome: null })) });
    await press('Скласти команди');
    expect(find(PROPOSE)!.disabled).toBe(true);

    await assign('a1', 1);
    await assign('b1', 1);
    expect(find(PROPOSE)!.disabled).toBe(false);
  });

  it('is not offered after the first match', async () => {
    await open({ teams: createGame().teams, teamCount: 3, matches: [createMatch()] });
    await press('Змінити склади');

    expect(find(PROPOSE)).toBeUndefined();
    expect(find('Зберегти склади')).toBeDefined();
  });

  it('is not offered to other players', async () => {
    await open({ isOrganizer: false });

    expect(find('Скласти команди')).toBeUndefined();
    expect(find(PROPOSE)).toBeUndefined();
  });

  it('keeps the draft when the proposal fails', async () => {
    await open();
    await press('Скласти команди');
    await assign('a1', 2);
    proposeTeams.mockRejectedValue(new ApiError(409, 'proposal_locked'));
    await press(PROPOSE);

    expect(context.error()).toContain('лише вручну');
    expect(teamOf('a1')).toBe('2');
  });
});
