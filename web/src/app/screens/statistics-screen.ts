import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { Api } from '../core/api';
import { errorText } from '../core/error-text';
import { formatAverage, formatMonth, formatPlayTime, formatShare, plural, shortNames } from '../core/format';
import { GroupStatistics, GroupSummary, LeaderRow, PairRow, PlayerRow } from '../core/models';

type Tab = 'mine' | 'leaders' | 'pairs';
type Ranking = 'scorers' | 'winners' | 'streaks';

interface PairView {
  key: string;
  place: number;
  names: string;
  isMine: boolean;
  share: string;
  detail: string;
}

@Component({
  selector: 'app-statistics-screen',
  template: `
    <header class="top">
      <button type="button" class="quiet" (click)="closed.emit()">Ігри</button>
      <span class="pill">{{ group().name }}</span>
    </header>
    <nav class="tabs" aria-label="Розділи статистики">
      @for (item of tabs; track item.id) {
        <button type="button" [attr.aria-current]="tab() === item.id ? 'page' : null" (click)="tab.set(item.id)">
          {{ item.name }}
        </button>
      }
    </nav>
    <main class="page">
      <select aria-label="Період" (change)="choose($event)">
        <option value="" [selected]="month() === null">Увесь час</option>
        @for (item of months(); track item) {
          <option [value]="item" [selected]="month() === item">{{ formatMonth(item) }}</option>
        }
      </select>
      @if (error(); as text) {
        <p class="banner danger" role="alert">{{ text }}</p>
        <button type="button" (click)="load()">Спробувати ще раз</button>
      } @else if (statistics(); as shown) {
        @switch (tab()) {
          @case ('mine') {
            @if (me(); as player) {
              <h1>{{ player.displayName }}</h1>
              <dl class="numbers">
                <div>
                  <dt>Ігри</dt>
                  <dd>{{ player.gamesAttended }}</dd>
                </div>
                <div>
                  <dt>Матчі</dt>
                  <dd>{{ player.matches }}</dd>
                </div>
                <div>
                  <dt>Перемоги</dt>
                  <dd>
                    {{ player.wins }}
                    @if (player.matches > 0) {
                      <small>{{ formatShare(player.wins, player.matches) }} матчів</small>
                    }
                  </dd>
                </div>
                <div>
                  <dt>Голи</dt>
                  <dd>
                    {{ player.goals }}
                    @if (player.matches > 0) {
                      <small>{{ formatAverage(player.goals, player.matches) }} за матч</small>
                    }
                  </dd>
                </div>
                <div>
                  <dt>Час на полі</dt>
                  <dd>{{ formatPlayTime(player.knownPlayTimeMs) }}</dd>
                </div>
                <div>
                  <dt>Найдовша серія</dt>
                  <dd>
                    {{ player.longestStreak }}
                    <small>поспіль за вечір</small>
                  </dd>
                </div>
              </dl>
              @if (player.matchesWithUnknownTime > 0) {
                <p class="hint">Матчів без записаного часу: {{ player.matchesWithUnknownTime }}. Час на полі показано без них.</p>
              }
            }
          }
          @case ('leaders') {
            <div class="segments" role="group" aria-label="Рейтинг">
              @for (item of rankings; track item.id) {
                <button type="button" [attr.aria-pressed]="ranking() === item.id" (click)="ranking.set(item.id)">
                  {{ item.name }}
                </button>
              }
            </div>
            @if (ranking() === 'streaks') {
              <p class="hint">Скільки матчів поспіль гравець зіграв за один вечір.</p>
            }
            <ol class="people ranking">
              @for (row of shown[ranking()]; track row.memberId) {
                <li [class.mine]="row.memberId === shown.memberId">
                  <span class="place">{{ row.place }}</span>
                  <span class="name">{{ nameOf(row.memberId) }}</span>
                  <span class="value">
                    <strong>{{ row.value }}</strong>
                    <small class="hint">{{ detailOf(row) }}</small>
                  </span>
                </li>
              }
            </ol>
            @if (shown[ranking()].length === 0) {
              <p class="empty">За цей період ще нічого показати.</p>
            }
          }
          @case ('pairs') {
            <p class="hint">
              Хто найчастіше виграє разом. Рахуються пари, які зіграли в одній команді щонайменше
              {{ plural(shown.minPairMatches, 'матч', 'матчі', 'матчів') }}.
            </p>
            <div class="segments" role="group" aria-label="Чиї зв'язки">
              <button type="button" [attr.aria-pressed]="!isOnlyMine()" (click)="isOnlyMine.set(false)">Усі</button>
              <button type="button" [attr.aria-pressed]="isOnlyMine()" (click)="isOnlyMine.set(true)">Мої</button>
            </div>
            <ol class="people ranking">
              @for (pair of pairs(); track pair.key) {
                <li [class.mine]="pair.isMine">
                  <span class="place">{{ pair.place }}</span>
                  <span class="name">{{ pair.names }}</span>
                  <span class="value">
                    <strong>{{ pair.share }}</strong>
                    <small class="hint">{{ pair.detail }}</small>
                  </span>
                </li>
              }
            </ol>
            @if (pairs().length === 0) {
              <p class="empty">Таких пар ще немає.</p>
            }
          }
        }
      } @else {
        <p class="empty">Завантажую…</p>
      }
    </main>
  `
})
export class StatisticsScreen implements OnInit {
  private readonly api = inject(Api);
  private requestNumber = 0;

  protected readonly tabs: { id: Tab; name: string }[] = [
    { id: 'mine', name: 'Моя' },
    { id: 'leaders', name: 'Рейтинги' },
    { id: 'pairs', name: "Зв'язки" }
  ];
  protected readonly rankings: { id: Ranking; name: string }[] = [
    { id: 'scorers', name: 'Голи' },
    { id: 'winners', name: 'Перемоги' },
    { id: 'streaks', name: 'Серія' }
  ];

  protected readonly tab = signal<Tab>('mine');
  protected readonly ranking = signal<Ranking>('scorers');
  protected readonly isOnlyMine = signal(false);
  protected readonly month = signal<string | null>(null);
  protected readonly months = signal<string[]>([]);
  protected readonly statistics = signal<GroupStatistics | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly formatMonth = formatMonth;
  protected readonly formatShare = formatShare;
  protected readonly formatAverage = formatAverage;
  protected readonly formatPlayTime = formatPlayTime;
  protected readonly plural = plural;

  readonly group = input.required<GroupSummary>();
  readonly closed = output<void>();

  private readonly players = computed(
    () => new Map((this.statistics()?.players ?? []).map(player => [player.memberId, player]))
  );
  private readonly names = computed(() =>
    shortNames([...this.players().values()].map(player => ({ id: player.memberId, name: player.displayName })))
  );
  protected readonly me = computed(() => this.players().get(this.statistics()?.memberId ?? ''));
  protected readonly pairs = computed(() =>
    (this.statistics()?.pairs ?? [])
      .map(pair => this.viewOf(pair))
      .filter(pair => pair.isMine || !this.isOnlyMine())
  );

  ngOnInit(): void {
    void this.load();
  }

  protected choose(event: Event): void {
    this.month.set((event.target as HTMLSelectElement).value || null);
    void this.load();
  }

  protected async load(): Promise<void> {
    const request = ++this.requestNumber;
    this.statistics.set(null);
    this.error.set(null);

    try {
      const statistics = await this.api.getStatistics(this.group().id, this.month());

      if (request === this.requestNumber) {
        this.statistics.set(statistics);
        this.months.set(statistics.months);
      }
    } catch (error) {
      if (request === this.requestNumber) {
        this.error.set(errorText(error));
      }
    }
  }

  protected nameOf(memberId: string): string {
    return this.names().get(memberId) ?? '';
  }

  protected detailOf({ memberId }: LeaderRow): string {
    const player = this.players().get(memberId) as PlayerRow;

    switch (this.ranking()) {
      case 'scorers':
        return `${formatAverage(player.goals, player.matches)} за матч`;
      case 'winners':
        return `${formatShare(player.wins, player.matches)} матчів`;
      default:
        return 'поспіль';
    }
  }

  private viewOf({ place, firstMemberId, secondMemberId, matches, wins }: PairRow): PairView {
    const myId = this.statistics()?.memberId;
    const [first, second] = [firstMemberId, secondMemberId]
      .map(id => this.nameOf(id))
      .sort((left, right) => left.localeCompare(right, 'uk'));

    return {
      key: `${firstMemberId}:${secondMemberId}`,
      place,
      names: `${first} і ${second}`,
      isMine: firstMemberId === myId || secondMemberId === myId,
      share: formatShare(wins, matches),
      detail: `${wins} з ${matches}`
    };
  }
}
