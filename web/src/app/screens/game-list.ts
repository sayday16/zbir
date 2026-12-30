import { Component, inject, output, signal } from '@angular/core';
import { Api } from '../core/api';
import { errorText } from '../core/error-text';
import { formatDateTime } from '../core/format';
import { GameSummary, GroupSummary } from '../core/models';
import { PhoneStorage } from '../core/storage';
import { waitForServer } from '../core/waking';
import { formatText } from '../game/match-format';
import { FormatChange, FormatEditor } from './format-editor';

interface GroupGames {
  group: GroupSummary;
  games: GameSummary[];
}

const LIST_KEY = 'groups';

@Component({
  selector: 'app-game-list',
  imports: [FormatEditor],
  template: `
    <main class="page">
      <h1>Ігри</h1>
      @if (error(); as text) {
        <p class="banner danger" role="alert">{{ text }}</p>
        <button type="button" (click)="load()">Спробувати ще раз</button>
      }
      @if (isWaking()) {
        <p class="banner" role="status">Сервер прокидається. Це займає до хвилини.</p>
      }
      @for (item of groups(); track item.group.id) {
        <section>
          <div class="between">
            <h2>{{ item.group.name }}</h2>
            <button type="button" (click)="statisticsOpened.emit(item.group)">Статистика</button>
          </div>
          @for (game of item.games; track game.id) {
            <button type="button" class="line" (click)="opened.emit(game.id)">{{ format(game.startsAt) }}</button>
          } @empty {
            <p class="empty">Ігор ще немає. Гра з'явиться після голосувалки в чаті.</p>
          }
          @if (isLoaded() && item.group.isOrganizer) {
            <div class="card">
              <div class="between">
                <h3>Формат ігор групи</h3>
                @if (editedGroupId() !== item.group.id) {
                  <button type="button" (click)="editedGroupId.set(item.group.id)">Змінити</button>
                }
              </div>
              @if (editedGroupId() === item.group.id) {
                <app-format-editor
                  [source]="item.group.format"
                  [teamCount]="item.group.teamCount"
                  [isBusy]="isSaving()"
                  (saved)="saveFormat(item.group.id, $event)"
                  (closed)="editedGroupId.set(null)"
                />
                <p class="hint">
                  Діє для нових ігор і тих, де ще не було матчів. Гра, якій задали окремий формат, не зміниться.
                </p>
                @if (formatError(); as text) {
                  <p class="banner danger" role="alert">{{ text }}</p>
                }
              } @else {
                <p>{{ formatText(item.group.format) }}, команд: {{ item.group.teamCount }}</p>
              }
            </div>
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
  protected readonly isWaking = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly editedGroupId = signal<string | null>(null);
  protected readonly isSaving = signal(false);
  protected readonly formatError = signal<string | null>(null);
  protected readonly format = formatDateTime;
  protected readonly formatText = formatText;

  readonly opened = output<string>();
  readonly statisticsOpened = output<GroupSummary>();

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.error.set(null);

    try {
      const groups = await waitForServer(
        () => this.api.getGroups(),
        () => this.isWaking.set(true)
      );
      const items = await Promise.all(
        groups.map(async group => ({ group, games: await this.api.getGames(group.id) }))
      );
      this.groups.set(items);
      this.isLoaded.set(true);
      this.storage.write(LIST_KEY, items);
    } catch (error) {
      this.error.set(errorText(error));
    } finally {
      this.isWaking.set(false);
    }
  }

  protected async saveFormat(groupId: string, { format, teamCount }: FormatChange): Promise<void> {
    this.isSaving.set(true);
    this.formatError.set(null);

    try {
      const group = await this.api.setGroupFormat(groupId, format, teamCount);
      this.groups.update(items => items.map(item => (item.group.id === groupId ? { ...item, group } : item)));
      this.storage.write(LIST_KEY, this.groups());
      this.editedGroupId.set(null);
    } catch (error) {
      this.formatError.set(errorText(error));
    } finally {
      this.isSaving.set(false);
    }
  }
}
