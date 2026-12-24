export class ServerClock {
  private errorMs = Infinity;

  constructor(private offsetMs = 0) {}

  get offset(): number {
    return this.offsetMs;
  }

  adjust(serverTime: string, sentAt: number, receivedAt: number): void {
    const errorMs = (receivedAt - sentAt) / 2;
    const offsetMs = Date.parse(serverTime) - (sentAt + receivedAt) / 2;
    const isPhoneClockChanged = Math.abs(offsetMs - this.offsetMs) > errorMs + this.errorMs;

    if (errorMs <= this.errorMs || isPhoneClockChanged) {
      this.offsetMs = offsetMs;
      this.errorMs = errorMs;
    }
  }
}
