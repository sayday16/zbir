import { Injectable, computed, inject, signal } from '@angular/core';
import { Clock } from '../core/clock';
import { errorText } from '../core/error-text';
import { shortNames, sortByName } from '../core/format';
import { GameState } from '../core/models';
import { Telegram } from '../core/telegram';
import { GameStore } from './game-store';
import { GameStores } from './game-stores';
import { Recorder } from './recorder';

@Injectable()
export class GameContext {
  private readonly stores = inject(GameStores);
  private readonly telegram = inject(Telegram);
  private readonly clock = inject(Clock);
  private readonly names = computed(() => shortNames(this.store().state()?.members ?? []));

  readonly store = signal<GameStore>(undefined!);
  readonly recorder = computed(() => new Recorder(this.store(), () => this.telegram.alarm()));
  readonly game = computed(() => this.store().state()!);
  readonly members = computed(() => sortByName(this.game().members));
  readonly serverNow = computed(() => {
    this.clock.now();

    return this.store().serverNow();
  });
  readonly isBusy = signal(false);
  readonly error = signal<string | null>(null);

  open(gameId: string): void {
    this.store.set(this.stores.open(gameId));
  }

  nameOf(memberId: string): string {
    return this.names().get(memberId) ?? 'Невідомий гравець';
  }

  fullNameOf(memberId: string): string {
    return this.game().members.find(member => member.id === memberId)?.name ?? 'Невідомий гравець';
  }

  teamNumber(teamId: string): number {
    return this.game().teams.find(team => team.id === teamId)?.number ?? 0;
  }

  change(request: () => Promise<GameState>): Promise<boolean> {
    return this.run(() => this.store().change(request));
  }

  async run(task: () => Promise<void>): Promise<boolean> {
    if (this.isBusy()) {
      return false;
    }

    this.isBusy.set(true);
    this.error.set(null);

    try {
      await task();

      return true;
    } catch (error) {
      this.error.set(errorText(error));

      return false;
    } finally {
      this.isBusy.set(false);
    }
  }
}
