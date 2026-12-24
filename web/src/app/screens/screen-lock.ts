import { Component, DestroyRef, inject } from '@angular/core';

@Component({ selector: 'app-screen-lock', template: '' })
export class ScreenLock {
  private lock: WakeLockSentinel | null = null;
  private isDestroyed = false;

  constructor() {
    const keepAwake = () => void this.keepAwake();
    keepAwake();
    document.addEventListener('visibilitychange', keepAwake);
    inject(DestroyRef).onDestroy(() => {
      this.isDestroyed = true;
      document.removeEventListener('visibilitychange', keepAwake);
      void this.lock?.release();
    });
  }

  private async keepAwake(): Promise<void> {
    if (document.hidden || !('wakeLock' in navigator)) {
      return;
    }

    try {
      this.lock = await navigator.wakeLock.request('screen');

      if (this.isDestroyed) {
        await this.lock.release();
      }
    } catch {
      this.lock = null;
    }
  }
}
