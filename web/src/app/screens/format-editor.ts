import { Component, computed, input, linkedSignal, output } from '@angular/core';
import { MatchFormat } from '../core/models';
import {
  FormatDraft,
  MAX_GOAL_LIMIT,
  MAX_MINUTES,
  MAX_PLAYERS_ON_FIELD,
  TEAM_COUNTS,
  draftOfFormat,
  findFormatProblem,
  formatOf
} from '../game/match-format';

export interface FormatChange {
  format: MatchFormat;
  teamCount: number;
}

@Component({
  selector: 'app-format-editor',
  template: `
    <label class="between">
      <span>Матч триває, хвилин</span>
      <input
        type="number"
        inputmode="numeric"
        min="1"
        [max]="maxMinutes"
        [value]="draft().minutes"
        (input)="change({ minutes: valueOf($event) })"
      />
    </label>
    <div class="between">
      <span>Ліміт голів</span>
      <span class="segments" role="group" aria-label="Ліміт голів">
        <button type="button" [attr.aria-pressed]="draft().hasGoalLimit" (click)="change({ hasGoalLimit: true })">Є</button>
        <button type="button" [attr.aria-pressed]="!draft().hasGoalLimit" (click)="change({ hasGoalLimit: false })">
          Немає
        </button>
      </span>
    </div>
    @if (draft().hasGoalLimit) {
      <label class="between">
        <span>Матч закінчується, коли команда забила голів</span>
        <input
          type="number"
          inputmode="numeric"
          min="1"
          [max]="maxGoalLimit"
          [value]="draft().goalLimit"
          (input)="change({ goalLimit: valueOf($event) })"
        />
      </label>
    }
    <label class="between">
      <span>Гравців на полі в команді</span>
      <input
        type="number"
        inputmode="numeric"
        min="1"
        [max]="maxPlayersOnField"
        [value]="draft().playersOnField"
        (input)="change({ playersOnField: valueOf($event) })"
      />
    </label>
    @if (teamCount() !== null) {
      <div class="between">
        <span>Скільки команд</span>
        <span class="segments" role="group" aria-label="Скільки команд">
          @for (count of teamCounts; track count) {
            <button type="button" [attr.aria-pressed]="chosenTeamCount() === count" (click)="chosenTeamCount.set(count)">
              {{ count }}
            </button>
          }
        </span>
      </div>
    }
    @if (problem(); as text) {
      <p class="banner warning" aria-live="polite">{{ text }}</p>
    }
    <div class="row">
      <button type="button" (click)="closed.emit()">Не зберігати</button>
      <button type="button" class="primary" [disabled]="problem() !== null || isBusy()" (click)="save()">
        Зберегти формат
      </button>
    </div>
  `
})
export class FormatEditor {
  readonly source = input.required<MatchFormat>();
  readonly teamCount = input<number | null>(null);
  readonly isBusy = input(false);
  readonly saved = output<FormatChange>();
  readonly closed = output<void>();

  protected readonly maxMinutes = MAX_MINUTES;
  protected readonly maxGoalLimit = MAX_GOAL_LIMIT;
  protected readonly maxPlayersOnField = MAX_PLAYERS_ON_FIELD;
  protected readonly teamCounts = TEAM_COUNTS;
  protected readonly draft = linkedSignal(() => draftOfFormat(this.source()));
  protected readonly chosenTeamCount = linkedSignal(() => this.teamCount() ?? 0);
  protected readonly problem = computed(() => findFormatProblem(this.draft()));

  protected valueOf(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected change(changes: Partial<FormatDraft>): void {
    this.draft.update(draft => ({ ...draft, ...changes }));
  }

  protected save(): void {
    this.saved.emit({ format: formatOf(this.draft()), teamCount: this.chosenTeamCount() });
  }
}
