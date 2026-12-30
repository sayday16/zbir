import { Component, computed, inject, signal } from '@angular/core';
import { Api } from '../core/api';
import { errorText } from '../core/error-text';
import { plural } from '../core/format';
import { ChatSummary, GameMember } from '../core/models';
import { GameContext } from '../game/game-context';
import { TEAM_COUNTS, formatText } from '../game/match-format';
import { FormatChange, FormatEditor } from './format-editor';

interface Draft {
  teamCount: number;
  teamOf: Map<string, number>;
  copiedIds: Set<string>;
}

@Component({
  selector: 'app-teams-tab',
  imports: [FormatEditor],
  template: `
    @if (missingText(); as text) {
      <p class="banner warning">{{ text }}</p>
    }
    <section class="card">
      <div class="between">
        <h2>Формат гри</h2>
        @if (canChangeFormat() && !isFormatOpen()) {
          <button type="button" (click)="isFormatOpen.set(true)">Змінити</button>
        }
      </div>
      @if (canChangeFormat() && isFormatOpen()) {
        <app-format-editor
          [source]="game().format"
          [isBusy]="context.isBusy()"
          (saved)="saveFormat($event)"
          (closed)="isFormatOpen.set(false)"
        />
      } @else {
        <p>{{ formatText(game().format) }}</p>
        @if (game().isOrganizer && game().matches.length > 0) {
          <p class="hint">Матчі вже були, тому формат цієї гри змінити не можна.</p>
        }
      }
    </section>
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
        @if (canPropose()) {
          <button
            type="button"
            class="wide"
            [disabled]="playersToSplit() < current.teamCount || context.isBusy()"
            (click)="propose()"
          >
            Запропонувати склади
          </button>
          <p class="hint">
            Ділить порівну за перемогами й голами тих, хто проголосував «+», і тих, кого ти додаси вручну. Ще одне
            натискання дасть інший варіант.
          </p>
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
  protected readonly teamCounts = TEAM_COUNTS;
  protected readonly formatText = formatText;
  protected readonly isFormatOpen = signal(false);
  protected readonly canChangeFormat = computed(() => this.game().isOrganizer && this.game().matches.length === 0);
  protected readonly canPropose = computed(() => this.game().isOrganizer && this.game().matches.length === 0);
  protected readonly draft = signal<Draft | null>(null);

  protected readonly playersToSplit = computed(() => {
    const voted = this.game().members.filter(member => member.willCome).map(member => member.id);

    return new Set([...voted, ...this.chosenLineups().flat()]).size;
  });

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
      .map(number => this.sizeText(number, numbers.filter(other => other === number).length))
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
      ? copiedDraft(previousLineups.map(lineup => lineup.filter(id => known.has(id))))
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
    const { teams, teamCount } = this.game();
    this.draft.set({ ...toDraft(teams.map(team => team.memberIds)), teamCount });
  }

  protected usePrevious(): void {
    this.draft.set(this.previousDraft());
  }

  protected setCount(teamCount: number): void {
    this.draft.update(draft => ({
      copiedIds: draft?.copiedIds ?? new Set(),
      teamCount,
      teamOf: new Map([...(draft?.teamOf ?? [])].filter(([, number]) => number <= teamCount))
    }));
  }

  protected assign(memberId: string, number: number): void {
    this.draft.update(draft => {
      const teamOf = new Map(draft!.teamOf);
      const copiedIds = new Set(draft!.copiedIds);
      copiedIds.delete(memberId);

      if (teamOf.get(memberId) === number) {
        teamOf.delete(memberId);
      } else {
        teamOf.set(memberId, number);
      }

      return { ...draft!, teamOf, copiedIds };
    });
  }

  protected async saveFormat({ format }: FormatChange): Promise<void> {
    if (await this.context.change(() => this.api.setGameFormat(this.game().id, format))) {
      this.isFormatOpen.set(false);
    }
  }

  protected async propose(): Promise<void> {
    const draft = this.draft();

    await this.context.run(async () => {
      const { lineups } = await this.api.proposeTeams(this.game().id, this.chosenLineups());

      if (this.draft() === draft) {
        this.draft.set(toDraft(lineups));
      }
    });
  }

  protected async save(): Promise<void> {
    if (await this.context.change(() => this.api.setTeams(this.game().id, this.lineups()))) {
      this.draft.set(null);
    }
  }

  private lineups(): string[][] {
    const teamOf = [...(this.draft()?.teamOf ?? [])];

    return this.numbers().map(number => teamOf.filter(([, other]) => other === number).map(([memberId]) => memberId));
  }

  private chosenLineups(): string[][] {
    const copiedIds = this.draft()?.copiedIds;

    return this.lineups().map(lineup => lineup.filter(id => !copiedIds?.has(id)));
  }

  private sizeText(number: number, size: number): string {
    const spare = size - this.game().format.playersOnField;
    const note = spare > 0 ? ` (на заміні ${spare})` : spare < 0 ? ` (бракує ${-spare})` : '';

    return `Команда ${number}: ${size}${note}`;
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
    teamCount: lineups.length,
    teamOf: new Map(lineups.flatMap((lineup, index) => lineup.map(id => [id, index + 1] as const))),
    copiedIds: new Set()
  };
}

function copiedDraft(lineups: string[][]): Draft {
  return { ...toDraft(lineups), copiedIds: new Set(lineups.flat()) };
}
