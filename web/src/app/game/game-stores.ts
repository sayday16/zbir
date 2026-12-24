import { Injectable, inject } from '@angular/core';
import { Api } from '../core/api';
import { PhoneStorage } from '../core/storage';
import { GAME_KEY, GameStore } from './game-store';

const RETRY_MS = 5000;
const REFRESH_MS = 15_000;
const EVENING_MS = 6 * 60 * 60 * 1000;

@Injectable({ providedIn: 'root' })
export class GameStores {
  private readonly api = inject(Api);
  private readonly storage = inject(PhoneStorage);
  private readonly stores = new Map<string, GameStore>();
  private openGameId: string | null = null;

  constructor() {
    for (const key of this.storage.keys(GAME_KEY)) {
      const store = this.find(key.slice(GAME_KEY.length));

      if (store.pending().length > 0) {
        void store.sync();
      }
    }

    setInterval(() => this.sync(), REFRESH_MS);
    setInterval(() => this.retry(), RETRY_MS);
    window.addEventListener('online', () => this.sync());
    document.addEventListener('visibilitychange', () => this.sync());
  }

  open(gameId: string): GameStore {
    this.openGameId = gameId;
    this.forgetOthers(gameId);
    const store = this.find(gameId);
    void store.sync();

    return store;
  }

  close(): void {
    this.openGameId = null;
  }

  findUnfinishedGameId(): string | null {
    return (
      [...this.stores.values()].find(store => store.pending().length > 0 || this.isRecordingNow(store))
        ?.gameId ?? null
    );
  }

  private isRecordingNow(store: GameStore): boolean {
    const state = store.state();

    return !!state?.recording?.mySessionId && store.serverNow() - Date.parse(state.startsAt) < EVENING_MS;
  }

  private find(gameId: string): GameStore {
    const store = this.stores.get(gameId) ?? new GameStore(gameId, this.api, this.storage);
    this.stores.set(gameId, store);

    return store;
  }

  private retry(): void {
    for (const store of this.stores.values()) {
      const isWaiting = store.gameId === this.openGameId && !document.hidden && store.connection() === 'offline';

      if (store.pending().length > 0 || isWaiting) {
        void store.sync();
      }
    }
  }

  private sync(): void {
    for (const store of this.stores.values()) {
      if (store.pending().length > 0 || (store.gameId === this.openGameId && !document.hidden)) {
        void store.sync();
      }
    }
  }

  private forgetOthers(gameId: string): void {
    for (const store of this.stores.values()) {
      if (store.gameId !== gameId && store.pending().length === 0 && store.unapplied().length === 0) {
        this.stores.delete(store.gameId);
        this.storage.remove(GAME_KEY + store.gameId);
      }
    }
  }
}
