import { DOCUMENT, Injectable, inject, signal } from '@angular/core';
import { SwUpdate } from '@angular/service-worker';

@Injectable({ providedIn: 'root' })
export class AppUpdate {
  private readonly worker = inject(SwUpdate);
  private readonly document = inject(DOCUMENT);

  readonly isReady = signal(false);

  constructor() {
    this.worker.versionUpdates.subscribe(event => {
      if (event.type === 'VERSION_READY') {
        this.isReady.set(true);
      }
    });
    this.document.addEventListener('visibilitychange', () => void this.check());
  }

  install(): void {
    this.document.location.reload();
  }

  private async check(): Promise<void> {
    if (this.document.hidden || !this.worker.isEnabled || this.isReady()) {
      return;
    }

    await this.worker.checkForUpdate().catch(() => false);
  }
}
