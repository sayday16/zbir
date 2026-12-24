import { Component, computed, inject, signal } from '@angular/core';
import { Api } from '../core/api';
import { Confirmation } from '../core/confirmation';
import { plural } from '../core/format';
import { GameMember } from '../core/models';
import { GameContext } from '../game/game-context';

@Component({
  selector: 'app-attendance-tab',
  template: `
    @if (!isStarted()) {
      <p class="empty">Присутність підтверджують після початку гри, бо одразу списується оплата.</p>
    } @else {
      @if (absent().length > 0) {
        <section>
          <h2>Хто прийшов?</h2>
          <p class="hint">Позначено тих, хто є у складах. З кожного підтвердженого спишеться оплата за гру.</p>
          <ul class="people">
            @for (member of absent(); track member.id) {
              <li>
                <label>
                  <input
                    type="checkbox"
                    [checked]="selected().has(member.id)"
                    (change)="toggle(member.id)"
                  />
                  {{ member.name }}
                </label>
              </li>
            }
          </ul>
          <button
            type="button"
            class="primary wide"
            [disabled]="selected().size === 0 || context.isBusy()"
            (click)="confirm()"
          >
            Підтвердити: {{ selected().size }}
          </button>
        </section>
      }
      @if (present().length > 0) {
        <section>
          <h2>Підтверджено ({{ present().length }})</h2>
          <ul class="people">
            @for (member of present(); track member.id) {
              <li>
                <span>{{ member.name }}</span>
                <button type="button" [disabled]="context.isBusy()" (click)="revoke(member)">Прибрати</button>
              </li>
            }
          </ul>
        </section>
      }
    }
  `
})
export class AttendanceTab {
  private readonly api = inject(Api);
  private readonly confirmation = inject(Confirmation);
  private readonly toggled = signal(new Set<string>());

  protected readonly context = inject(GameContext);
  protected readonly absent = computed(() => this.context.members().filter(member => !member.hasAttended));
  protected readonly present = computed(() => this.context.members().filter(member => member.hasAttended));
  protected readonly isStarted = computed(
    () => this.context.serverNow() >= Date.parse(this.context.game().startsAt)
  );

  protected readonly selected = computed(() => {
    const playing = new Set(this.context.game().teams.flatMap(team => team.memberIds));

    return new Set(
      this.absent()
        .map(member => member.id)
        .filter(id => playing.has(id) !== this.toggled().has(id))
    );
  });

  protected toggle(memberId: string): void {
    this.toggled.update(toggled => {
      const changed = new Set(toggled);

      if (!changed.delete(memberId)) {
        changed.add(memberId);
      }

      return changed;
    });
  }

  protected async confirm(): Promise<void> {
    const memberIds = [...this.selected()];
    const people = plural(memberIds.length, 'гравця', 'гравців', 'гравців');

    if (
      (await this.confirmation.ask(`Підтвердити ${people}? З кожного спишеться оплата за гру.`, 'Підтвердити')) &&
      (await this.context.change(() => this.api.confirmAttendance(this.context.game().id, memberIds)))
    ) {
      this.toggled.set(new Set());
    }
  }

  protected async revoke(member: GameMember): Promise<void> {
    if (await this.confirmation.ask(`${member.name} не було на грі? Оплату за гру буде повернуто на баланс.`, 'Прибрати')) {
      await this.context.change(() => this.api.revokeAttendance(this.context.game().id, member.id));
    }
  }
}
