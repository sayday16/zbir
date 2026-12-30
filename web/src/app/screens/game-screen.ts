import { Component, OnInit, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { Clock } from '../core/clock';
import { Confirmation } from '../core/confirmation';
import { reasonText } from '../core/error-text';
import { formatDateTime, plural } from '../core/format';
import { Telegram } from '../core/telegram';
import { actionText } from '../game/action-text';
import { GameContext } from '../game/game-context';
import { AttendanceTab } from './attendance-tab';
import { MatchesTab } from './matches-tab';
import { PlayerTab } from './player-tab';
import { RecordTab } from './record-tab';
import { TeamsTab } from './teams-tab';

type Tab = 'record' | 'teams' | 'attendance' | 'matches' | 'player';

@Component({
  selector: 'app-game-screen',
  imports: [RecordTab, TeamsTab, AttendanceTab, MatchesTab, PlayerTab],
  providers: [GameContext],
  template: `
    <header class="top">
      <button type="button" class="quiet" (click)="closed.emit()">Ігри</button>
      <span class="pill" [class.warning]="isWaiting()" aria-live="polite">{{ statusText() }}</span>
    </header>
    @if (context.store().state(); as game) {
      <p class="date">{{ format(game.startsAt) }}</p>
      <nav class="tabs" aria-label="Розділи гри">
        @for (item of tabs(); track item.id) {
          <button type="button" [attr.aria-current]="tab() === item.id ? 'page' : null" (click)="open(item.id)">
            {{ item.name }}
          </button>
        }
      </nav>
      <main class="page">
        @if (context.store().connection() === 'signedOut') {
          <p class="banner danger" role="alert">
            Вхід застарів. Закрий застосунок і відкрий знову з чату з ботом. Збережені дії не зникнуть.
          </p>
        }
        @if (context.store().connection() === 'refused' && context.store().pending().length > 0) {
          <div class="banner danger" role="alert">
            <p>Сервер не приймає збережені дії: {{ refusalText() }}</p>
            <button type="button" (click)="discard()">Видалити їх з телефона</button>
          </div>
        }
        @if (context.store().unapplied(); as unapplied) {
          @if (unapplied.length > 0) {
            <div class="banner warning" role="alert">
              <p>Ці дії не змінили рахунок:</p>
              <ul>
                @for (item of unapplied; track item.action.id) {
                  <li>{{ describe(item.action) }}. {{ item.outcome === 'late' ? lateText : reason(item.reason) }}</li>
                }
              </ul>
              <button type="button" (click)="context.store().dismissUnapplied()">Зрозуміло</button>
            </div>
          }
        }
        @if (context.error(); as text) {
          <p class="banner danger" role="alert">{{ text }}</p>
        }
        @switch (tab()) {
          @case ('record') {
            <app-record-tab />
          }
          @case ('teams') {
            <app-teams-tab />
          }
          @case ('attendance') {
            <app-attendance-tab />
          }
          @case ('matches') {
            <app-matches-tab />
          }
          @case ('player') {
            <app-player-tab />
          }
        }
      </main>
    } @else {
      <main class="page"><p class="empty">{{ emptyText() }}</p></main>
    }
  `
})
export class GameScreen implements OnInit {
  private readonly clock = inject(Clock);
  private readonly telegram = inject(Telegram);
  private readonly confirmation = inject(Confirmation);

  protected readonly context = inject(GameContext);
  protected readonly tab = signal<Tab>('record');
  protected readonly format = formatDateTime;
  protected readonly reason = reasonText;
  protected readonly lateText = 'Запис уже забрали, дію перегляне організатор.';

  readonly gameId = input.required<string>();
  readonly closed = output<void>();

  protected readonly tabs = computed(() => {
    const { isOrganizer, lateActionCount, voting } = this.context.game();
    const matches = lateActionCount > 0 ? `Матчі (${lateActionCount})` : 'Матчі';

    return [
      { id: 'record' as Tab, name: 'Запис' },
      { id: 'teams' as Tab, name: 'Склади' },
      ...(isOrganizer ? [{ id: 'attendance' as Tab, name: 'Присутні' }] : []),
      { id: 'matches' as Tab, name: matches },
      ...(voting ? [{ id: 'player' as Tab, name: 'Гравець' }] : [])
    ];
  });

  protected readonly isWaiting = computed(() => {
    const store = this.context.store();

    return store.connection() !== 'online' || store.pending().length > 0;
  });

  protected readonly statusText = computed(() => {
    const store = this.context.store();
    const count = store.pending().length;
    const actions = plural(count, 'дія', 'дії', 'дій');

    if (store.connection() === 'offline') {
      return count > 0 ? `Немає зв'язку, на телефоні ${actions}` : "Немає зв'язку";
    }

    if (count > 0) {
      return `На телефоні ${actions}`;
    }

    return store.connection() === 'online' ? 'Усе надіслано' : 'Оновлюю…';
  });

  protected readonly refusalText = computed(() => reasonText(this.context.store().refusalCode()));

  protected readonly emptyText = computed(() => {
    switch (this.context.store().connection()) {
      case 'offline':
        return "Немає зв'язку. Гра відкриється, щойно він з'явиться.";
      case 'signedOut':
        return 'Вхід застарів. Закрий застосунок і відкрий знову з чату з ботом.';
      case 'refused':
        return this.refusalText();
      default:
        return 'Завантажую…';
    }
  });

  constructor() {
    effect(() => {
      this.clock.now();
      untracked(() => this.context.recorder().tick());
    });
    effect(() => this.telegram.confirmClosing(this.context.store().pending().length > 0));
  }

  ngOnInit(): void {
    this.context.open(this.gameId());
  }

  protected describe = (action: Parameters<typeof actionText>[0]): string => actionText(action, this.context);

  protected open(tab: Tab): void {
    this.context.error.set(null);
    this.tab.set(tab);
  }

  protected async discard(): Promise<void> {
    if (await this.confirmation.ask('Видалити ненадіслані дії? Повернути їх не можна.', 'Видалити', true)) {
      this.context.store().discardPending();
    }
  }
}
