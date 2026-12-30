import { ApiError, NoConnectionError } from './api';

const LONGEST_WAKING_MS = 90_000;
const RETRY_MS = 3000;

export async function waitForServer<T>(request: () => Promise<T>, onWaiting: () => void): Promise<T> {
  const startedAt = Date.now();

  while (true) {
    try {
      return await request();
    } catch (error) {
      if (!navigator.onLine || !isUnavailable(error) || Date.now() - startedAt >= LONGEST_WAKING_MS) {
        throw error;
      }
    }

    onWaiting();
    await new Promise(resolve => setTimeout(resolve, RETRY_MS));
  }
}

function isUnavailable(error: unknown): boolean {
  return error instanceof NoConnectionError || (error instanceof ApiError && error.isTemporary);
}
