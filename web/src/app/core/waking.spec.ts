import { ApiError, NoConnectionError } from './api';
import { waitForServer } from './waking';

describe('waitForServer', () => {
  beforeEach(() => void vi.useFakeTimers());

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it('repeats the request until the server wakes up', async () => {
    const onWaiting = vi.fn();
    const request = vi
      .fn<() => Promise<string>>()
      .mockRejectedValueOnce(new NoConnectionError())
      .mockRejectedValueOnce(new ApiError(503, null))
      .mockResolvedValue('ready');

    const result = waitForServer(request, onWaiting);
    await vi.advanceTimersByTimeAsync(6000);

    await expect(result).resolves.toBe('ready');
    expect(onWaiting).toHaveBeenCalledTimes(2);
  });

  it('does not wait when the server answers at once', async () => {
    const onWaiting = vi.fn();

    await expect(waitForServer(async () => 'ready', onWaiting)).resolves.toBe('ready');
    expect(onWaiting).not.toHaveBeenCalled();
  });

  it('gives up after a minute and a half', async () => {
    const request = vi.fn(() => Promise.reject(new NoConnectionError()));

    const result = expect(waitForServer(request, () => undefined)).rejects.toBeInstanceOf(NoConnectionError);
    await vi.advanceTimersByTimeAsync(90_000);

    await result;
    expect(request).toHaveBeenCalledTimes(31);
  });

  it('shows a refusal at once', async () => {
    const request = vi.fn(() => Promise.reject(new ApiError(401, null)));

    await expect(waitForServer(request, () => undefined)).rejects.toBeInstanceOf(ApiError);
    expect(request).toHaveBeenCalledOnce();
  });

  it('does not wait without internet', async () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false);
    const request = vi.fn(() => Promise.reject(new NoConnectionError()));

    await expect(waitForServer(request, () => undefined)).rejects.toBeInstanceOf(NoConnectionError);
    expect(request).toHaveBeenCalledOnce();
  });
});
