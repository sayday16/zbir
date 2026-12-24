import { Injectable, signal } from '@angular/core';

const TICK_MS = 200;

@Injectable({ providedIn: 'root' })
export class Clock {
  private readonly current = signal(Date.now());

  readonly now = this.current.asReadonly();

  constructor() {
    setInterval(() => this.current.set(Date.now()), TICK_MS);
  }
}
