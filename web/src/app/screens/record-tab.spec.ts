import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Api } from '../core/api';
import { Confirmation } from '../core/confirmation';
import { Match } from '../core/models';
import { GameContext } from '../game/game-context';
import { createGame, createMatch } from '../../testing/evening';
import { FakeServer } from '../../testing/fake-server';
import { RecordTab } from './record-tab';

const goals = [
  { memberId: 'a1', elapsedMs: 1000 },
  { memberId: 'a2', elapsedMs: 2000 }
];
const finished = createMatch({
  goals,
  firstScore: 2,
  isFinished: true,
  durationMs: 2000,
  winnerTeamId: 'a'
});

describe('RecordTab', () => {
  let fixture: ComponentFixture<RecordTab>;
  let context: GameContext;
  let confirmation: Confirmation;

  const open = async (match: Match): Promise<void> => {
    localStorage.clear();
    const server = new FakeServer(createGame({ matches: [match] }));
    TestBed.configureTestingModule({ providers: [GameContext, { provide: Api, useValue: server.api }] });
    context = TestBed.inject(GameContext);
    confirmation = TestBed.inject(Confirmation);
    context.open('game');
    await context.store().sync();
    fixture = TestBed.createComponent(RecordTab);
    await fixture.whenStable();
  };
  const press = (text: string): void => {
    const buttons = [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')];
    buttons.find(button => button.textContent.trim().startsWith(text))!.click();
  };
  const answer = async (isConfirmed: boolean): Promise<void> => {
    confirmation.answer(isConfirmed);
    await Promise.resolve();
    await Promise.resolve();
  };
  const matches = (): Match[] => context.game().matches;

  it('undoes a goal of the current match without a question', async () => {
    await open(createMatch({ goals: goals.slice(0, 1), firstScore: 1 }));
    press('Скасувати гол');

    expect(confirmation.question()).toBeNull();
    expect(matches()[0]!.goals).toHaveLength(0);
  });

  it('does not offer to undo goals of a finished match', async () => {
    await open(finished);

    expect((fixture.nativeElement as HTMLElement).textContent).not.toContain('Скасувати гол');
    context.recorder().undo();
    expect(matches()[0]).toMatchObject({ isFinished: true, firstScore: 2 });
  });

  it('offers to reopen a match right after the deciding goal', async () => {
    await open(createMatch({ goals: goals.slice(0, 1), firstScore: 1, startedAt: new Date(Date.now() - 5000).toISOString() }));
    context.recorder().score('a2');
    await fixture.whenStable();

    expect((fixture.nativeElement as HTMLElement).textContent).toContain('повернути матч');
  });

  it('shows the pause and continues the match', async () => {
    await open(createMatch({ startedAt: new Date(Date.now() - 5000).toISOString() }));
    press('Пауза');
    await fixture.whenStable();
    const page = fixture.nativeElement as HTMLElement;

    expect(page.textContent).toContain('Матч на паузі');
    expect([...page.querySelectorAll<HTMLButtonElement>('.player')].every(button => button.disabled)).toBe(true);

    await new Promise(resolve => setTimeout(resolve, 650));
    press('Продовжити');
    await fixture.whenStable();
    expect(page.textContent).not.toContain('Матч на паузі');
  });

  it('lets a player of the sitting team enter for one match', async () => {
    await open(createMatch({ startedAt: new Date(Date.now() - 5000).toISOString() }));
    const page = fixture.nativeElement as HTMLElement;
    press('Заміна');
    await fixture.whenStable();
    press(context.nameOf('a1'));
    await fixture.whenStable();
    expect(page.textContent).toContain('команда 3');
    expect(page.textContent).not.toContain('команда 2');

    press(context.nameOf('c1'));
    await fixture.whenStable();
    expect(matches()[0]!.guestMemberIds).toEqual(['c1']);
    expect(page.querySelector('.field')!.textContent).toContain(context.nameOf('c1'));
  });

  it('asks before cancelling the start', async () => {
    await open(createMatch());
    press('Скасувати початок');
    await answer(false);
    expect(matches()).toHaveLength(1);

    press('Скасувати початок');
    await answer(true);
    expect(matches()).toHaveLength(0);
  });

  it('does not cancel a match that changed while the question was open', async () => {
    await open(createMatch());
    press('Скасувати початок');
    context.recorder().score('a1');
    await answer(true);

    expect(matches()[0]!.goals).toHaveLength(1);
  });
});
