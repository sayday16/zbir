import { Injectable, signal } from '@angular/core';

export interface Question {
  text: string;
  action: string;
  isDangerous: boolean;
}

@Injectable({ providedIn: 'root' })
export class Confirmation {
  private resolve: (isConfirmed: boolean) => void = () => undefined;

  readonly question = signal<Question | null>(null);

  ask(text: string, action: string, isDangerous = false): Promise<boolean> {
    this.answer(false);
    this.question.set({ text, action, isDangerous });

    return new Promise(resolve => (this.resolve = resolve));
  }

  answer(isConfirmed: boolean): void {
    this.question.set(null);
    this.resolve(isConfirmed);
  }
}
