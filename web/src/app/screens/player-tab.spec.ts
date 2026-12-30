import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Api, ApiError } from '../core/api';
import { GameState, Voting } from '../core/models';
import { GameContext } from '../game/game-context';
import { createGame } from '../../testing/evening';
import { PlayerTab } from './player-tab';

describe('PlayerTab', () => {
  let fixture: ComponentFixture<PlayerTab>;
  let context: GameContext;
  let state: GameState;
  const voteForPlayer = vi.fn<Api['voteForPlayer']>();

  const page = (): HTMLElement => fixture.nativeElement as HTMLElement;
  const text = (): string => page().textContent.replace(/\s+/g, ' ');
  const button = (): HTMLButtonElement | null => page().querySelector('button');
  const names = (): string[] => [...page().querySelectorAll('li')].map(item => item.textContent.trim());
  const choose = async (name: string): Promise<void> => {
    const row = [...page().querySelectorAll('li')].find(item => item.textContent.trim() === name)!;
    row.querySelector('input')!.click();
    await fixture.whenStable();
  };
  const open = async (voting: Partial<Voting>, presentIds = ['a1', 'b1', 'c1']): Promise<void> => {
    localStorage.clear();
    const game = createGame();
    state = {
      ...game,
      members: game.members.map(member => ({ ...member, hasAttended: presentIds.includes(member.id) })),
      voting: { ...game.voting!, phase: 'open', ...voting }
    };
    voteForPlayer.mockReset();
    voteForPlayer.mockImplementation((_, candidateId) => {
      state = { ...state, voting: { ...state.voting!, myCandidateId: candidateId, voterCount: 1 } };

      return Promise.resolve(state);
    });
    const api = { getGame: () => Promise.resolve(state), voteForPlayer } as unknown as Api;
    TestBed.configureTestingModule({ providers: [GameContext, { provide: Api, useValue: api }] });
    context = TestBed.inject(GameContext);
    context.open('game');
    await context.store().sync();
    fixture = TestBed.createComponent(PlayerTab);
    await fixture.whenStable();
  };

  it('offers present players except me', async () => {
    await open({});

    expect(names()).toEqual(['Гравець a1', 'Гравець b1']);
    expect(button()!.disabled).toBe(true);
  });

  it('sends the chosen player and shows the vote', async () => {
    await open({});
    await choose('Гравець b1');
    button()!.click();
    await vi.waitFor(() => expect(text()).toContain('Твій голос: Гравець b1'));

    expect(voteForPlayer).toHaveBeenCalledExactlyOnceWith('game', 'b1');
    expect(text()).toContain('Проголосувало: 1 людина');
  });

  it('lets change the vote but not repeat it', async () => {
    await open({ myCandidateId: 'a1', voterCount: 1 });
    expect(button()!.disabled).toBe(true);

    await choose('Гравець b1');
    expect(button()!.disabled).toBe(false);
    expect(button()!.textContent.trim()).toBe('Змінити голос');
  });

  it('does not let an absent player vote', async () => {
    await open({}, ['a1', 'b1', 'b2']);

    expect(button()).toBeNull();
    expect(names()).toEqual([]);
    expect(text()).toContain('Голосують лише ті');
  });

  it('keeps the choice when the vote is refused', async () => {
    await open({});
    voteForPlayer.mockRejectedValue(new ApiError(409, 'voting_closed'));
    await choose('Гравець a1');
    button()!.click();
    await vi.waitFor(() => expect(context.error()).toBe('Голосування зараз закрите.'));

    expect(text()).not.toContain('Твій голос');
    expect(page().querySelector<HTMLInputElement>('input:checked')).not.toBeNull();
  });

  it('shows a shared title', async () => {
    await open({ phase: 'finished', voterCount: 6, winnerIds: ['b1', 'a1'], winnerVotes: 2 });

    expect(text()).toContain('Гравці вечора');
    expect([...page().querySelectorAll('.winner')].map(item => item.textContent)).toEqual(['Гравець a1', 'Гравець b1']);
    expect(text()).toContain('По 2 голоси. Проголосувало: 6 людей.');
  });

  it.each([
    [0, 'ніхто не голосував'],
    [2, 'проголосувало менше 3 людей']
  ])('explains why there is no winner after %i votes', async (voterCount, reason) => {
    await open({ phase: 'finished', voterCount });

    expect(text()).toContain(`Гравця вечора немає: ${reason}.`);
  });

  it('explains what the voting waits for', async () => {
    await open({ phase: 'waiting', startsAt: new Date(Date.now() - 1000).toISOString() });
    expect(text()).toContain('хоча б трьох гравців');
  });
});
