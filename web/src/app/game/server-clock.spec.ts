import { ServerClock } from './server-clock';

const at = (milliseconds: number): string => new Date(milliseconds).toISOString();

describe('ServerClock', () => {
  it('corrects a phone clock that is ahead', () => {
    const clock = new ServerClock();
    clock.adjust(at(100_050), 220_000, 220_100);

    expect(clock.offset).toBe(-120_000);
  });

  it('ignores a less precise answer and follows a changed phone clock', () => {
    const clock = new ServerClock();
    clock.adjust(at(1000), 950, 1050);
    clock.adjust(at(12_000), 5000, 15_000);
    expect(clock.offset).toBe(0);

    clock.adjust(at(20_000), 79_000, 81_000);
    expect(clock.offset).toBe(-60_000);
  });
});
