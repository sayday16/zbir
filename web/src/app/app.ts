import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { AppUpdate } from './core/app-update';
import { Confirmation } from './core/confirmation';
import { GroupSummary } from './core/models';
import { PhoneStorage } from './core/storage';
import { Telegram } from './core/telegram';
import { GameStores } from './game/game-stores';
import { GameList } from './screens/game-list';
import { GameScreen } from './screens/game-screen';
import { StatisticsScreen } from './screens/statistics-screen';

@Component({
  selector: 'app-root',
  imports: [GameList, GameScreen, StatisticsScreen],
  template: `
    @if (!telegram.userId) {
      <main class="page"><p class="empty">Відкрий застосунок у Telegram: чат з ботом, кнопка «Гра».</p></main>
    } @else {
      @if (storage.isBroken()) {
        <p class="banner danger" role="alert">
          Телефон не зберігає дії. Не закривай застосунок, доки все не надішлеться.
        </p>
      } @else if (update.isReady()) {
        <div class="banner update" role="status">
          <span>Є нова версія. Записані дії збережуться.</span>
          <button type="button" class="primary" (click)="update.install()">Оновити</button>
        </div>
      }
      @if (gameId(); as id) {
        <app-game-screen [gameId]="id" (closed)="close()" />
      } @else if (statisticsGroup(); as group) {
        <app-statistics-screen [group]="group" (closed)="close()" />
      } @else {
        <app-game-list (opened)="gameId.set($event)" (statisticsOpened)="statisticsGroup.set($event)" />
      }
    }
    @if (confirmation.question(); as question) {
      <div class="overlay">
        <div class="dialog" role="alertdialog" aria-modal="true" aria-labelledby="question">
          <p id="question">{{ question.text }}</p>
          <div class="row">
            <button type="button" (click)="confirmation.answer(false)">Ні</button>
            <button
              type="button"
              class="primary"
              [class.destructive]="question.isDangerous"
              (click)="confirmation.answer(true)"
            >
              {{ question.action }}
            </button>
          </div>
        </div>
      </div>
    }
  `
})
export class App {
  private readonly stores = inject(GameStores);

  protected readonly telegram = inject(Telegram);
  protected readonly update = inject(AppUpdate);
  protected readonly storage = inject(PhoneStorage);
  protected readonly confirmation = inject(Confirmation);
  protected readonly gameId = signal(this.stores.findUnfinishedGameId());
  protected readonly statisticsGroup = signal<GroupSummary | null>(null);
  private readonly canGoBack = computed(() => this.gameId() !== null || this.statisticsGroup() !== null);

  constructor() {
    this.telegram.start();
    effect(() => this.telegram.showBackButton(this.canGoBack()));
    effect(() => {
      if (this.telegram.backPresses() > 0) {
        untracked(() => this.goBack());
      }
    });
  }

  protected close(): void {
    this.stores.close();
    this.gameId.set(null);
    this.statisticsGroup.set(null);
  }

  private goBack(): void {
    if (this.confirmation.question()) {
      this.confirmation.answer(false);
    } else {
      this.close();
    }
  }
}
