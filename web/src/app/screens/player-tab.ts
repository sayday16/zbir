import { Component, computed, inject, linkedSignal } from '@angular/core';
import { Api } from '../core/api';
import { formatDateTime, plural } from '../core/format';
import { GameContext } from '../game/game-context';

@Component({
  selector: 'app-player-tab',
  template: `
    @if (voting(); as current) {
      @switch (current.phase) {
        @case ('waiting') {
          <p class="empty">{{ waitingText() }}</p>
        }
        @case ('open') {
          <section>
            <h2>Хто гравець вечора?</h2>
            <p class="hint">
              Голосування закінчиться: {{ format(current.endsAt) }}. Хто за кого голосував, не побачить ніхто.
            </p>
            <p>{{ votersText() }}</p>
            @if (canVote()) {
              @if (current.myCandidateId; as candidateId) {
                <p class="banner" role="status">Твій голос: {{ context.fullNameOf(candidateId) }}. Його можна змінити.</p>
              }
              <ul class="people">
                @for (member of candidates(); track member.id) {
                  <li>
                    <label>
                      <input
                        type="radio"
                        name="candidate"
                        [checked]="selected() === member.id"
                        (change)="selected.set(member.id)"
                      />
                      {{ member.name }}
                    </label>
                  </li>
                }
              </ul>
              <button type="button" class="primary wide" [disabled]="!isChanged() || context.isBusy()" (click)="vote()">
                {{ current.myCandidateId ? 'Змінити голос' : 'Проголосувати' }}
              </button>
            } @else {
              <p class="empty">Голосують лише ті, чию присутність підтвердив організатор.</p>
            }
          </section>
        }
        @case ('finished') {
          @if (winnerNames().length > 0) {
            <section class="card center">
              <h2>{{ winnerNames().length === 1 ? 'Гравець вечора' : 'Гравці вечора' }}</h2>
              @for (name of winnerNames(); track $index) {
                <p class="winner">{{ name }}</p>
              }
              <p class="hint">{{ winnerVotesText() }}. {{ votersText() }}.</p>
            </section>
          } @else {
            <p class="empty">
              Гравця вечора немає: {{ current.voterCount === 0 ? 'ніхто не голосував' : 'проголосувало менше 3 людей' }}.
            </p>
          }
        }
      }
    }
  `
})
export class PlayerTab {
  private readonly api = inject(Api);
  private readonly me = computed(() => this.context.game().myMemberId);

  protected readonly context = inject(GameContext);
  protected readonly format = formatDateTime;
  protected readonly voting = computed(() => this.context.game().voting);
  protected readonly present = computed(() => this.context.members().filter(member => member.hasAttended));
  protected readonly canVote = computed(() => this.present().some(member => member.id === this.me()));
  protected readonly candidates = computed(() => this.present().filter(member => member.id !== this.me()));
  protected readonly myCandidateId = computed(() => this.voting()?.myCandidateId ?? null);
  protected readonly selected = linkedSignal(() => this.myCandidateId());

  protected readonly isChanged = computed(
    () =>
      this.selected() !== this.myCandidateId() &&
      this.candidates().some(member => member.id === this.selected())
  );

  protected readonly waitingText = computed(() => {
    const startsAt = this.voting()!.startsAt;

    return this.context.serverNow() < Date.parse(startsAt)
      ? `Початок голосування за гравця вечора: ${this.format(startsAt)}. Воно відкриється, коли організатор підтвердить присутність.`
      : 'Голосування почнеться, коли організатор підтвердить присутність хоча б трьох гравців.';
  });

  protected readonly votersText = computed(
    () => `Проголосувало: ${plural(this.voting()!.voterCount, 'людина', 'людини', 'людей')}`
  );

  protected readonly winnerNames = computed(() =>
    this.voting()!
      .winnerIds.map(id => this.context.fullNameOf(id))
      .sort((left, right) => left.localeCompare(right, 'uk'))
  );

  protected readonly winnerVotesText = computed(() => {
    const votes = plural(this.voting()!.winnerVotes, 'голос', 'голоси', 'голосів');

    return this.winnerNames().length === 1 ? votes : `По ${votes}`;
  });

  protected async vote(): Promise<void> {
    const candidateId = this.selected();

    if (candidateId) {
      await this.context.change(() => this.api.voteForPlayer(this.context.game().id, candidateId));
    }
  }
}
