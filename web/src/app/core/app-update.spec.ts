import { TestBed } from '@angular/core/testing';
import { SwUpdate, VersionEvent } from '@angular/service-worker';
import { Subject } from 'rxjs';
import { AppUpdate } from './app-update';

describe('AppUpdate', () => {
  const versionUpdates = new Subject<VersionEvent>();
  const checkForUpdate = vi.fn(() => Promise.reject(new Error('offline')));
  let update: AppUpdate;

  beforeEach(() => {
    checkForUpdate.mockClear();
    TestBed.configureTestingModule({
      providers: [{ provide: SwUpdate, useValue: { isEnabled: true, versionUpdates, checkForUpdate } }]
    });
    update = TestBed.inject(AppUpdate);
  });

  it('offers an update only when the new version is downloaded', () => {
    versionUpdates.next({ type: 'VERSION_DETECTED', version: { hash: 'new' } });
    expect(update.isReady()).toBe(false);

    versionUpdates.next({
      type: 'VERSION_READY',
      currentVersion: { hash: 'old' },
      latestVersion: { hash: 'new' }
    });
    expect(update.isReady()).toBe(true);
  });

  it('looks for a new version when the app is shown again, even without internet', async () => {
    document.dispatchEvent(new Event('visibilitychange'));
    await Promise.resolve();

    expect(checkForUpdate).toHaveBeenCalled();
    expect(update.isReady()).toBe(false);
  });
});
