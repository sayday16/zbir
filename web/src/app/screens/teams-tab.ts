import { Component, computed, inject, signal } from '@angular/core';
import { Api } from '../core/api';
import { errorText } from '../core/error-text';
import { plural } from '../core/format';
import { ChatSummary, GameMember } from '../core/models';
import { GameContext } from '../game/game-context';

const MIN_TEAMS = 3;
const MAX_TEAMS = 4;

type Draft = { teamCount: number; teamOf: Map<string, number> };

@Component({
  selector: 'app-teams-tab',
  template: `
    @if (missingText(); as text) {
      <p class="banner warning">{{ text }}</p>
    }
    @if (draft(); as current) {
      <section>
        <div class="between">
          <h2>Скільки команд</h2>
          <div class="segments" role="group" aria-label="Кількість команд">
            @for (count of teamCounts; track count) {
              <button type="button" [attr.aria-pressed]="current.teamCount === count" (click)="setCount(count)">
                {{ count }}
              </button>
            }
          </div>
        </div>
        @if (previousDraft()) {
          <button type="button" class="wide" (click)="usePrevious()">Узяти склади минулої гри</button>
        }
        <p class="hint">{{ sizesText() }}</p>
      </section>
    } @else {
      @for (team of game().teams; track team.id) {
        <section class="card">
          <h2 class="team-{{ team.number }}">Команда {{ team.number }}</h2>
          <p>{{ namesText(team.memberIds) }}</p>
        </section>
      } @empty {
        <p class="empty">Складів ще немає.</p>
      }
      @if (game().isOrganizer) {
        <button type="button" class="primary wide" (click)="edit()">
          {{ game().teams.length > 0 ? 'Змінити склади' : 'Скласти команди' }}
        </button>
      }
    }
    @for (group of groups(); track group.name) {
      <section>
        <h2>{{ group.name }} ({{ group.members.length }})</h2>
        <ul class="people">
          @for (member of group.members; track member.id) {
            <li>
              <span>{{ member.name }}</span>
              @if (draft(); as current) {
                <span class="segments" role="group" [attr.aria-label]="'Команда гравця ' + member.name">
                  @for (number of numbers(); track number) {
                    <button
                      type="button"
                      class="team-{{ number }}"
                      [attr.aria-pressed]="current.teamOf.get(member.id) === number"
                      (click)="assign(member.id, number)"
                    >
                      {{ number }}
                    </button>
                  }
                </span>
              }
            </li>
          }
        </ul>
      </section>
    }
    @if (draft()) {
      <div class="row sticky">
        <button type="button" (click)="draft.set(null)">Не зберігати</button>
        <button type="button" class="primary" [disabled]="context.isBusy()" (click)="save()">Зберегти склади</button>
      </div>
    }
  `
})
export class TeamsTab {
  private readonly api = inject(Api);
  private readonly chat = signal<ChatSummary | null>(null);

  protected readonly context = inject(GameContext);
  protected readonly game = this.context.game;
  protected readonly teamCounts = [MIN_TEAMS, MAX_TEAMS];
  protected readonly draft = signal<Draft | null>(null);

  protected readonly groups = computed(() => {
    const members = this.context.members();
    const answered = (willCome: boolean | null): GameMember[] =>
      members.filter(member => member.willCome === willCome);

    return [
      { name: 'Будуть', members: answered(true) },
      { name: 'Не будуть', members: answered(false) },
      { name: 'Ще не голосували', members: answered(null) }
    ].filter(group => group.members.length > 0);
  });

  protected readonly numbers = computed(() =>
    Array.from({ length: this.draft()?.teamCount ?? 0 }, (_, index) => index + 1)
  );

  protected readonly sizesText = computed(() => {
    const numbers = [...(this.draft()?.teamOf.values() ?? [])];

    return this.numbers()
      .map(number => `Команда ${number}: ${numbers.filter(other => other === number).length}`)
      .join(', ');
  });

  protected readonly missingText = computed(() => {
    const chat = this.chat();

    return chat?.peopleCount && chat.peopleCount > chat.joinedCount
      ? `У чаті ${plural(chat.peopleCount, 'людина', 'людини', 'людей')}, у списку ${chat.joinedCount}. ` +
          'Решті нагадай натиснути «Приєднатися»: кнопку надсилає команда /join у групі.'
      : null;
  });

  protected readonly previousDraft = computed(() => {
    const { previousLineups, members } = this.game();
    const known = new Set(members.map(member => member.id));

    return previousLineups.length > 0
      ? toDraft(previousLineups.map(lineup => lineup.filter(id => known.has(id))))
      : null;
  });

  constructor() {
    if (this.game().isOrganizer) {
      void this.loadChat();
    }
  }

  protected namesText(memberIds: string[]): string {
    return memberIds.map(id => this.context.nameOf(id)).join(', ') || 'Нікого';
  }

  protected edit(): void {
    this.draft.set(toDraft(this.game().teams.map(team => team.memberIds)));
  }

  protected usePrevious(): void {
    this.draft.set(this.previousDraft());
  }

  protected setCount(teamCount: number): void {
    this.draft.update(draft => ({
      teamCount,
      teamOf: new Map([...(draft?.teamOf ?? [])].filter(([, number]) => number <= teamCount))
    }));
  }

  protected assign(memberId: string, number: number): void {
    this.draft.update(draft => {
      const teamOf = new Map(draft!.teamOf);

      if (teamOf.get(memberId) === number) {
        teamOf.delete(memberId);
      } else {
        teamOf.set(memberId, number);
      }

      return { ...draft!, teamOf };
    });
  }

  protected async save(): Promise<void> {
    const { teamOf } = this.draft()!;
    const lineups = this.numbers().map(number =>
      [...teamOf].filter(([, other]) => other === number).map(([memberId]) => memberId)
    );

    if (await this.context.change(() => this.api.setTeams(this.game().id, lineups))) {
      this.draft.set(null);
    }
  }

  private async loadChat(): Promise<void> {
    try {
      this.chat.set(await this.api.getChat(this.game().groupId));
    } catch (error) {
      console.warn(errorText(error));
    }
  }
}

function toDraft(lineups: string[][]): Draft {
  return {
    teamCount: Math.max(MIN_TEAMS, lineups.length),
    teamOf: new Map(lineups.flatMap((lineup, index) => lineup.map(id => [id, index + 1] as const)))
  };
}
