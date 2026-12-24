import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Api } from '../core/api';
import { formatElapsed, formatTime } from '../core/format';
import { LateAction, Match } from '../core/models';
import { actionText } from '../game/action-text';
import { GameContext } from '../game/game-context';
import { MatchDraft, draftOf, newDraft } from '../game/match-draft';
import { currentMatch, mustHaveWinner } from '../game/match-rules';
import { MatchEditor } from './match-editor';

@Component({
  selector: 'app-matches-tab',
  imports: [MatchEditor],
  template: `
    @if (draft(); as open) {
      <app-match-editor [source]="open" (closed)="draft.set(null)" />
    } @else {
      @if (game().lateActionCount > 0) {
        <section class="card">
          <h2>Запізнілі дії ({{ game().lateActionCount }})</h2>
          <p class="hint">
            Вони надійшли з телефона, у якого вже забрали запис, і рахунок не змінили. За потреби виправ матч, потім
            познач дію розглянутою.
          </p>
          <ul class="people">
            @for (item of lateActions(); track item.action.id) {
              <li>
                <span>
                  {{ describe(item) }}
                  <small class="hint">Від: {{ context.nameOf(item.memberId) }}, {{ formatTime(item.receivedAt) }}</small>
                </span>
                <button type="button" [disabled]="context.isBusy()" (click)="review(item)">Розглянуто</button>
              </li>
            } @empty {
              <li>{{ isLateFailed() ? "Не вдалося завантажити. Перевір інтернет." : 'Завантажую…' }}</li>
            }
          </ul>
        </section>
      }
      @for (match of matches(); track match.id) {
        <section class="card">
          <div class="between">
            <h2>Матч {{ match.number }}</h2>
            <span class="hint">{{ durationText(match) }}</span>
          </div>
          <p class="result">
            Команда {{ context.teamNumber(match.firstTeamId) }}
            <strong>{{ match.firstScore }} : {{ match.secondScore }}</strong>
            команда {{ context.teamNumber(match.secondTeamId) }}
          </p>
          @if (match.goals.length > 0) {
            <p>{{ goalsText(match) }}</p>
          }
          @for (item of match.substitutions; track item.elapsedMs) {
            <p class="hint">
              Заміна {{ formatElapsed(item.elapsedMs) }}: {{ context.nameOf(item.inMemberId) }} замість
              {{ context.nameOf(item.outMemberId) }}
            </p>
          }
          @if (game().isOrganizer && match.isFinished) {
            <button type="button" (click)="draft.set(draftOf(match))">Виправити</button>
          }
        </section>
      } @empty {
        <p class="empty">Матчів ще немає.</p>
      }
      @if (canAdd()) {
        <button type="button" class="wide" (click)="add()">Додати зіграний матч</button>
      }
    }
  `
})
export class MatchesTab {
  private readonly api = inject(Api);

  protected readonly context = inject(GameContext);
  protected readonly game = this.context.game;
  protected readonly draft = signal<MatchDraft | null>(null);
  protected readonly lateActions = signal<LateAction[]>([]);
  protected readonly isLateFailed = signal(false);
  protected readonly matches = computed(() => [...this.game().matches].reverse());
  protected readonly canAdd = computed(
    () => this.game().isOrganizer && this.game().teams.length > 1 && !currentMatch(this.game().matches)
  );
  private readonly lateActionCount = computed(() => this.game().lateActionCount);

  protected readonly draftOf = draftOf;
  protected readonly formatTime = formatTime;
  protected readonly formatElapsed = formatElapsed;

  constructor() {
    effect(() => {
      if (this.lateActionCount() > 0) {
        untracked(() => void this.loadLateActions());
      }
    });
  }

  protected describe(item: LateAction): string {
    return actionText(item.action, this.context);
  }

  protected durationText(match: Match): string {
    if (!match.isFinished) {
      return 'триває';
    }

    return match.durationMs === null ? 'час невідомий' : formatElapsed(match.durationMs);
  }

  protected goalsText(match: Match): string {
    return match.goals
      .map(goal =>
        goal.elapsedMs === null
          ? this.context.nameOf(goal.memberId)
          : `${this.context.nameOf(goal.memberId)} ${formatElapsed(goal.elapsedMs)}`
      )
      .join(', ');
  }

  protected add(): void {
    const { teams, matches, nextPair, format } = this.game();
    const number = (matches.at(-1)?.number ?? 0) + 1;
    const first = teams.find(team => team.id === nextPair?.firstTeamId) ?? teams[0]!;
    const second = teams.find(team => team.id === nextPair?.secondTeamId) ?? teams[1]!;
    this.draft.set(newDraft({ number, format, mustHaveWinner: mustHaveWinner(number, teams) }, first, second));
  }

  protected async review(item: LateAction): Promise<void> {
    if (await this.context.change(() => this.api.reviewLateAction(this.game().id, item.action.id))) {
      this.lateActions.update(items => items.filter(other => other !== item));
    }
  }

  private async loadLateActions(): Promise<void> {
    try {
      this.lateActions.set(await this.api.getLateActions(this.game().id));
      this.isLateFailed.set(false);
    } catch {
      this.isLateFailed.set(true);
    }
  }
}
