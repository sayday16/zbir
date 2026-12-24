import { Component, inject, output, signal } from '@angular/core';
import { Api } from '../core/api';
import { errorText } from '../core/error-text';
import { formatDateTime } from '../core/format';
import { GameSummary, GroupSummary } from '../core/models';
import { PhoneStorage } from '../core/storage';

interface GroupGames {
  group: GroupSummary;
  games: GameSummary[];
}

const LIST_KEY = 'groups';

@Component({
  selector: 'app-game-list',
  template: `
    <main class="page">
      <h1>Ігри</h1>
      @if (error(); as text) {
        <p class="banner danger" role="alert">{{ text }}</p>
        <button type="button" (click)="load()">Спробувати ще раз</button>
      }
      @for (item of groups(); track item.group.id) {
        <section>
          <h2>{{ item.group.name }}</h2>
          @for (game of item.games; track game.id) {
            <button type="button" class="line" (click)="opened.emit(game.id)">{{ format(game.startsAt) }}</button>
          } @empty {
            <p class="empty">Ігор ще немає. Гра з'явиться після голосувалки в чаті.</p>
          }
        </section>
      } @empty {
        @if (isLoaded()) {
          <p class="empty">Тебе ще немає в списку гравців. Напиши /join у чаті групи.</p>
        } @else if (!error()) {
          <p class="empty">Завантажую…</p>
        }
      }
    </main>
  `
})
export class GameList {
  private readonly api = inject(Api);
  private readonly storage = inject(PhoneStorage);

  protected readonly groups = signal(this.storage.read<GroupGames[]>(LIST_KEY) ?? []);
  protected readonly isLoaded = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly format = formatDateTime;

  readonly opened = output<string>();

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.error.set(null);

    try {
      const groups = await this.api.getGroups();
      const items = await Promise.all(
        groups.map(async group => ({ group, games: await this.api.getGames(group.id) }))
      );
      this.groups.set(items);
      this.isLoaded.set(true);
      this.storage.write(LIST_KEY, items);
    } catch (error) {
      this.error.set(errorText(error));
    }
  }
}
