import { Component, computed, inject, input, linkedSignal, output } from '@angular/core';
import { Api } from '../core/api';
import { MatchReport } from '../core/models';
import { GameContext } from '../game/game-context';
import { MatchDraft, SubstitutionDraft, findProblem, newDraft, reportOf, scoreOf } from '../game/match-draft';

type Side = 'firstLineup' | 'secondLineup';

@Component({
  selector: 'app-match-editor',
  template: `
    <h2>{{ draft().matchId ? 'Виправити матч' : 'Додати матч' }} {{ draft().number }}</h2>
    <p class="result">
      Команда {{ context.teamNumber(draft().firstTeamId) }}
      <strong>{{ score()[0] }} : {{ score()[1] }}</strong>
      команда {{ context.teamNumber(draft().secondTeamId) }}
    </p>
    @if (!draft().matchId) {
      <div class="pair">
        @for (slot of slots; track slot) {
          <div class="segments" role="group" [attr.aria-label]="slot === 0 ? 'Перша команда' : 'Друга команда'">
            @for (team of context.game().teams; track team.id) {
              <button
                type="button"
                class="team-{{ team.number }}"
                [attr.aria-pressed]="teamIds()[slot] === team.id"
                [disabled]="teamIds()[slot === 0 ? 1 : 0] === team.id"
                (click)="chooseTeam(slot, team.id)"
              >
                {{ team.number }}
              </button>
            }
          </div>
        }
      </div>
    }
    <section>
      <h3>Голи</h3>
      @for (goal of draft().goals; track goal.id) {
        <div class="goal">
          <select aria-label="Хто забив" [value]="goal.memberId" (change)="changeGoal(goal.id, { memberId: valueOf($event) })">
            <option value="" [selected]="!players().includes(goal.memberId)">Хто забив?</option>
            @for (id of players(); track id) {
              <option [value]="id" [selected]="id === goal.memberId">{{ context.nameOf(id) }}</option>
            }
          </select>
          <input
            aria-label="Час гола"
            placeholder="хв:сек"
            maxlength="6"
            [value]="goal.time"
            (input)="changeGoal(goal.id, { time: valueOf($event) })"
          />
          <button type="button" (click)="removeGoal(goal.id)">Прибрати</button>
        </div>
      }
      <button type="button" (click)="addGoal()">Додати гол</button>
    </section>
    <section>
      <label class="between">
        <span>Тривалість</span>
        <input
          placeholder="хв:сек"
          maxlength="6"
          [value]="draft().duration"
          (input)="change({ duration: valueOf($event) })"
        />
      </label>
      <p class="hint">Якщо не знаєш часу, залиш поле порожнім: він вважатиметься невідомим.</p>
    </section>
    @for (side of sides; track side) {
      <section>
        <h3>Грали за команду {{ context.teamNumber(teamIds()[side === 'firstLineup' ? 0 : 1]) }}</h3>
        <div class="chips">
          @for (id of draft()[side]; track id) {
            <button type="button" [attr.aria-label]="'Прибрати зі складу: ' + context.fullNameOf(id)" (click)="removePlayer(side, id)">
              {{ context.nameOf(id) }} ×
            </button>
          }
        </div>
        <select aria-label="Додати гравця" (change)="addPlayer(side, $event)">
          <option value="">Додати гравця</option>
          @for (member of others(); track member.id) {
            <option [value]="member.id">{{ member.name }}</option>
          }
        </select>
      </section>
    }
    <section>
      <h3>Починали на лавці</h3>
      <div class="chips">
        @for (id of players(); track id) {
          <button type="button" [attr.aria-pressed]="draft().benchMemberIds.includes(id)" (click)="toggleBench(id)">
            {{ context.nameOf(id) }}
          </button>
        }
      </div>
    </section>
    <section>
      <h3>Заміни</h3>
      @for (item of draft().substitutions; track item.id) {
        <div class="substitution">
          <select aria-label="Хто вийшов" (change)="changeSubstitution(item.id, { outMemberId: valueOf($event) })">
            <option value="" [selected]="!players().includes(item.outMemberId)">Хто вийшов?</option>
            @for (id of players(); track id) {
              <option [value]="id" [selected]="id === item.outMemberId">{{ context.nameOf(id) }}</option>
            }
          </select>
          <select aria-label="Хто зайшов" (change)="changeSubstitution(item.id, { inMemberId: valueOf($event) })">
            <option value="" [selected]="!players().includes(item.inMemberId)">Хто зайшов?</option>
            @for (id of players(); track id) {
              <option [value]="id" [selected]="id === item.inMemberId">{{ context.nameOf(id) }}</option>
            }
          </select>
          <input
            aria-label="Час заміни"
            placeholder="хв:сек"
            maxlength="6"
            [value]="item.time"
            (input)="changeSubstitution(item.id, { time: valueOf($event) })"
          />
          <button type="button" (click)="removeSubstitution(item.id)">Прибрати</button>
        </div>
      }
      <button type="button" (click)="addSubstitution()">Додати заміну</button>
    </section>
    @if (problem(); as text) {
      <p class="banner warning" aria-live="polite">{{ text }}</p>
    }
    <div class="row sticky">
      <button type="button" (click)="closed.emit()">Не зберігати</button>
      <button type="button" class="primary" [disabled]="problem() !== null || context.isBusy()" (click)="save()">
        Зберегти
      </button>
    </div>
  `
})
export class MatchEditor {
  private readonly api = inject(Api);
  private readonly newMatchId = crypto.randomUUID();

  protected readonly context = inject(GameContext);
  protected readonly slots = [0, 1] as const;
  protected readonly sides: Side[] = ['firstLineup', 'secondLineup'];

  readonly source = input.required<MatchDraft>();
  readonly closed = output<void>();

  protected readonly draft = linkedSignal(() => this.source());
  protected readonly score = computed(() => scoreOf(this.draft()));
  protected readonly problem = computed(() => findProblem(this.draft()));
  protected readonly teamIds = computed(() => [this.draft().firstTeamId, this.draft().secondTeamId] as const);
  protected readonly players = computed(() => [...this.draft().firstLineup, ...this.draft().secondLineup]);
  protected readonly others = computed(() =>
    this.context.members().filter(member => !this.players().includes(member.id))
  );

  protected valueOf(event: Event): string {
    return (event.target as HTMLInputElement | HTMLSelectElement).value;
  }

  protected change(changes: Partial<MatchDraft>): void {
    this.draft.update(draft => ({ ...draft, ...changes }));
  }

  protected chooseTeam(slot: 0 | 1, teamId: string): void {
    const ids = slot === 0 ? [teamId, this.teamIds()[1]] : [this.teamIds()[0], teamId];
    const [first, second] = ids.map(id => this.context.game().teams.find(team => team.id === id)!);
    this.draft.set({ ...newDraft(this.draft(), first!, second!), duration: this.draft().duration });
  }

  protected addGoal(): void {
    this.change({
      goals: [...this.draft().goals, { id: crypto.randomUUID(), memberId: '', time: '', savedMs: null }]
    });
  }

  protected changeGoal(id: string, changes: { memberId?: string; time?: string }): void {
    this.change({ goals: this.draft().goals.map(goal => (goal.id === id ? { ...goal, ...changes } : goal)) });
  }

  protected removeGoal(id: string): void {
    this.change({ goals: this.draft().goals.filter(goal => goal.id !== id) });
  }

  protected toggleBench(memberId: string): void {
    const { benchMemberIds } = this.draft();
    this.change({
      benchMemberIds: benchMemberIds.includes(memberId)
        ? benchMemberIds.filter(id => id !== memberId)
        : [...benchMemberIds, memberId]
    });
  }

  protected addSubstitution(): void {
    this.change({
      substitutions: [
        ...this.draft().substitutions,
        { id: crypto.randomUUID(), outMemberId: '', inMemberId: '', time: '', savedMs: null }
      ]
    });
  }

  protected changeSubstitution(id: string, changes: Partial<SubstitutionDraft>): void {
    this.change({
      substitutions: this.draft().substitutions.map(item => (item.id === id ? { ...item, ...changes } : item))
    });
  }

  protected removeSubstitution(id: string): void {
    this.change({ substitutions: this.draft().substitutions.filter(item => item.id !== id) });
  }

  protected removePlayer(side: Side, memberId: string): void {
    this.change({
      [side]: this.draft()[side].filter(id => id !== memberId),
      benchMemberIds: this.draft().benchMemberIds.filter(id => id !== memberId)
    });
  }

  protected addPlayer(side: Side, event: Event): void {
    const memberId = this.valueOf(event);
    (event.target as HTMLSelectElement).value = '';

    if (memberId) {
      this.change({ [side]: [...this.draft()[side], memberId] });
    }
  }

  protected async save(): Promise<void> {
    if (await this.context.change(() => this.send(this.draft(), reportOf(this.draft())))) {
      this.closed.emit();
    }
  }

  private send(draft: MatchDraft, report: MatchReport): ReturnType<Api['getGame']> {
    const gameId = this.context.game().id;

    return draft.matchId
      ? this.api.correctMatch(gameId, draft.matchId, report)
      : this.api.addMatch(gameId, {
          id: this.newMatchId,
          firstTeamId: draft.firstTeamId,
          secondTeamId: draft.secondTeamId,
          report
        });
  }
}
