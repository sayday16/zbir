import { Injectable, inject, signal } from '@angular/core';
import { Telegram } from './telegram';

@Injectable({ providedIn: 'root' })
export class PhoneStorage {
  private readonly prefix = `zbir:${inject(Telegram).userId}:`;

  readonly isBroken = signal(false);

  read<T>(key: string): T | null {
    try {
      const value = localStorage.getItem(this.prefix + key);

      return value === null ? null : (JSON.parse(value) as T);
    } catch {
      return null;
    }
  }

  write(key: string, value: unknown): void {
    try {
      localStorage.setItem(this.prefix + key, JSON.stringify(value));
      this.isBroken.set(false);
    } catch {
      this.isBroken.set(true);
    }
  }

  remove(key: string): void {
    try {
      localStorage.removeItem(this.prefix + key);
    } catch {
      this.isBroken.set(true);
    }
  }

  keys(start: string): string[] {
    const fullStart = this.prefix + start;

    try {
      return Object.keys(localStorage)
        .filter(key => key.startsWith(fullStart))
        .map(key => key.slice(this.prefix.length));
    } catch {
      return [];
    }
  }
}
