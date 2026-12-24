import { Component, computed, inject, signal } from '@angular/core';
import { Api } from '../core/api';
import { Confirmation } from '../core/confirmation';
import { formatElapsed, formatTime } from '../core/format';
import { Match, Team } from '../core/models';
import { Telegram } from '../core/telegram';
import { GameContext } from '../game/game-context';
import { formatText } from '../game/match-format';
import { canMove, latestMatch, regularTimeMs, undoGoal } from '../game/match-rules';
import { ScreenLock } from './screen-lock';

type Panel = 'move' | 'handOver';

@Component({
  selector: 'app-record-tab',
  imports: [ScreenLock],
  template: `
    @if (recorder().isMine()) {
      <app-screen-lock />
    }
    @if (game().teams.length === 0) {
      <p class="empty">Складів ще немає. Організатор задає їх на вкладці «Склади».</p>
    } @else if (panel(); as open) {
      <section>
        @if (open === 'move') {
          @if (movingId(); as memberId) {
            <h2>{{ context.fullNameOf(memberId) }}: у яку команду?</h2>
            @for (team of game().teams; track team.id) {
              <button
                type="button"
                class="line"
                [disabled]="!canMove(game().teams, memberId, team.id)"
                (click)="move(memberId, team.id)"
              >
                Команда {{ team.number }}, гравців: {{ team.memberIds.length }}
              </button>
            }
            <p class="hint">
              Команда не може лишитися порожньою, а інша стати більшою за неї більш ніж на 2 гравців. Для обміну
              переведи одного, потім іншого назад.
            </p>
          } @else {
            <h2>Хто переходить?</h2>
            <p class="hint">
              {{ match() ? 'Поточний матч догравають у старому складі. ' : '' }}Склад зміниться з наступного матчу.
            </p>
            @for (group of movable(); track group.name) {
              <h3>{{ group.name }}</h3>
              <div class="chips">
                @for (id of group.memberIds; track id) {
                  <button type="button" (click)="movingId.set(id)">{{ context.nameOf(id) }}</button>
                }
              </div>
            }
          }
        } @else {
          <h2>Кому передати запис?</h2>
          @if (!isEverythingSent()) {
            <p class="banner warning">Передати можна, коли є інтернет і всі дії надіслано.</p>
          }
          @for (member of candidates(); track member.id) {
            <button type="button" class="line" [disabled]="!isEverythingSent()" (click)="handOver(member.id)">
              {{ member.name }}
            </button>
          } @empty {
            <p class="empty">Немає кому: потрібен гравець, який може записувати, з прив'язаним Telegram.</p>
          }
        }
        <button type="button" (click)="closePanel()">Назад</button>
      </section>
    } @else {
      @if (match(); as current) {
        <section class="live">
          <p class="hint center">{{ phaseText(current) }}</p>
          <p class="timer" [class.over]="isOver(current)" role="timer">{{ timer(current) }}</p>
          <div class="score">
            <span class="team-{{ context.teamNumber(current.firstTeamId) }}">
              Команда {{ context.teamNumber(current.firstTeamId) }}
            </span>
            <strong>{{ current.firstScore }} : {{ current.secondScore }}</strong>
            <span class="team-{{ context.teamNumber(current.secondTeamId) }}">
              Команда {{ context.teamNumber(current.secondTeamId) }}
            </span>
          </div>
          <div class="field">
            @for (side of sides(current); track side.teamId) {
              <div class="side">
                @for (id of side.memberIds; track id) {
                  <button
                    type="button"
                    class="player fill-{{ context.teamNumber(side.teamId) }}"
                    [disabled]="!recorder().isMine()"
                    [attr.aria-label]="'Гол: ' + context.fullNameOf(id)"
                    (click)="score(id)"
                  >
                    {{ context.nameOf(id) }}
                    <small>{{ goalTimes(current, id) }}</small>
                  </button>
                }
              </div>
            }
          </div>
          @if (recorder().isMine() && recorder().phase(current) === 'grace') {
            <button type="button" class="primary wide" (click)="recorder().finish()">
              Закрити зараз ({{ graceSeconds(current) }})
            </button>
          }
        </section>
      } @else {
        @if (latest(); as finished) {
          <p class="result">
            Матч {{ finished.number }}: команда {{ context.teamNumber(finished.firstTeamId) }}
            <strong>{{ finished.firstScore }} : {{ finished.secondScore }}</strong>
            команда {{ context.teamNumber(finished.secondTeamId) }}
          </p>
        }
        <section class="card">
          <h2>Наступний матч</h2>
          <p class="hint">{{ formatText(game().format) }}</p>
          @if (recorder().isMine()) {
            <div class="pair">
              @for (slot of slots; track slot) {
                <div class="segments" role="group" [attr.aria-label]="slot === 0 ? 'Перша команда' : 'Друга команда'">
                  @for (team of game().teams; track team.id) {
                    <button
                      type="button"
                      class="team-{{ team.number }}"
                      [attr.aria-pressed]="pair()[slot] === team.id"
                      (click)="choose(slot, team.id)"
                    >
                      {{ team.number }}
                    </button>
                  }
                </div>
              }
            </div>
            <button type="button" class="primary wide big" [disabled]="!canStart()" (click)="start()">
              Почати матч
            </button>
          } @else if (game().nextPair; as next) {
            <p>
              Команда {{ context.teamNumber(next.firstTeamId) }} і команда {{ context.teamNumber(next.secondTeamId) }}
            </p>
          } @else {
            <p class="hint">Пару вибере записувач.</p>
          }
        </section>
      }
      @if (recorder().isMine()) {
        @if (recorder().undoableGoal(); as goal) {
          <button type="button" class="wide" (click)="undo()">
            Скасувати гол: {{ context.nameOf(goal.memberId) }}
          </button>
        } @else if (match()) {
          <button type="button" class="wide" (click)="cancelStart()">Скасувати початок матчу</button>
        }
        <div class="row">
          <button type="button" (click)="panel.set('move')">Перехід гравця</button>
          <button type="button" (click)="panel.set('handOver')">Передати запис</button>
        </div>
      } @else {
        <section class="card">
          <p>{{ recordingText() }}</p>
          @if (game().canRecord) {
            <button type="button" class="primary wide" [disabled]="context.isBusy()" (click)="take()">
              {{ game().recording ? 'Забрати запис' : 'Узяти запис' }}
            </button>
          } @else {
            <p class="hint">
                Записувати може організатор або гравець команди, яка сидить. Якщо команд дві, будь-який їхній гравець.
              </p>
          }
        </section>
      }
    }
  `
})
export class RecordTab {
  private readonly api = inject(Api);
  private readonly confirmation = inject(Confirmation);
  private readonly telegram = inject(Telegram);
  private readonly chosenPair = signal<{ matchCount: number; teamIds: [string, string] } | null>(null);

  protected readonly context = inject(GameContext);
  protected readonly game = this.context.game;
  protected readonly recorder = this.context.recorder;
  protected readonly canMove = canMove;
  protected readonly formatText = formatText;
  protected readonly slots = [0, 1] as const;
  protected readonly panel = signal<Panel | null>(null);
  protected readonly movingId = signal<string | null>(null);

  protected readonly match = computed(() => this.recorder().match());
  protected readonly latest = computed(() => latestMatch(this.game().matches));

  protected readonly pair = computed((): [string | null, string | null] => {
    const chosen = this.chosenPair();
    const next = this.game().nextPair;

    return chosen?.matchCount === this.game().matches.length
      ? chosen.teamIds
      : [next?.firstTeamId ?? null, next?.secondTeamId ?? null];
  });

  protected readonly canStart = computed(() => {
    const [first, second] = this.pair().map(id => this.game().teams.find(team => team.id === id));

    return !!first?.memberIds.length && !!second?.memberIds.length && first !== second;
  });

  protected readonly candidates = computed(() =>
    this.context.members().filter(member => member.canRecord && member.id !== this.game().myMemberId)
  );

  protected readonly isEverythingSent = computed(
    () => this.context.store().connection() === 'online' && this.context.store().pending().length === 0
  );

  protected readonly movable = computed(() => {
    const { teams } = this.game();
    const members = this.context.members();
    const playing = new Set(teams.flatMap(team => team.memberIds));

    return [
      ...teams.map((team: Team) => ({ name: `Команда ${team.number}`, memberIds: team.memberIds })),
      { name: 'Без команди', memberIds: members.map(member => member.id).filter(id => !playing.has(id)) }
    ].filter(group => group.memberIds.length > 0);
  });

  protected readonly recordingText = computed(() => {
    const recording = this.game().recording;

    if (!recording) {
      return 'Зараз ніхто не записує.';
    }

    const lastAction = recording.lastActionAt ? `, остання дія о ${formatTime(recording.lastActionAt)}` : '';

    return `Записує ${this.context.fullNameOf(recording.memberId)}${lastAction}.`;
  });

  protected isOver(match: Match): boolean {
    this.context.serverNow();

    return this.recorder().phase(match) !== 'regular';
  }

  protected timer(match: Match): string {
    this.context.serverNow();
    const elapsed = this.recorder().elapsed(match);

    return formatElapsed(this.recorder().phase(match) === 'grace' ? regularTimeMs(match) : elapsed);
  }

  protected phaseText(match: Match): string {
    this.context.serverNow();

    switch (this.recorder().phase(match)) {
      case 'golden':
        return `Матч ${match.number}: до першого гола`;
      case 'grace':
        return `Матч ${match.number}: час вийшов, ще можна додати гол до свистка`;
      default:
        return `Матч ${match.number}`;
    }
  }

  protected graceSeconds(match: Match): number {
    this.context.serverNow();

    return Math.ceil(this.recorder().graceLeft(match) / 1000);
  }

  protected sides(match: Match): { teamId: string; memberIds: string[] }[] {
    return [
      { teamId: match.firstTeamId, memberIds: match.firstLineup },
      { teamId: match.secondTeamId, memberIds: match.secondLineup }
    ];
  }

  protected goalTimes(match: Match, memberId: string): string {
    return match.goals
      .filter(goal => goal.memberId === memberId)
      .map(goal => (goal.elapsedMs === null ? 'гол' : `гол ${formatElapsed(goal.elapsedMs)}`))
      .join(', ');
  }

  protected score(memberId: string): void {
    this.telegram.tap();
    this.recorder().score(memberId);
  }

  protected choose(slot: 0 | 1, teamId: string): void {
    const [first, second] = this.pair();
    const teamIds: [string, string] =
      slot === 0
        ? [teamId, second === teamId ? (first ?? '') : (second ?? '')]
        : [first === teamId ? (second ?? '') : (first ?? ''), teamId];
    this.chosenPair.set({ matchCount: this.game().matches.length, teamIds });
  }

  protected start(): void {
    const [first, second] = this.pair();
    this.telegram.tap();
    this.recorder().start(first!, second!);
  }

  protected async undo(): Promise<void> {
    const latest = this.latest();
    const goal = this.recorder().undoableGoal();

    if (latest?.isFinished && goal) {
      const score = `${latest.firstScore}:${latest.secondScore}`;
      const isConfirmed = await this.confirmation.ask(
        undoGoal(latest).isFinished
          ? `Матч ${latest.number} уже завершено ${score}. Скасувати гол (${this.context.nameOf(goal.memberId)})? Рахунок зміниться.`
          : `Матч ${latest.number} уже завершено ${score}. Скасувати гол (${this.context.nameOf(goal.memberId)}) і продовжити матч?`,
        'Скасувати гол',
        true
      );

      if (!isConfirmed || !this.isUnchanged(latest)) {
        return;
      }
    }

    this.recorder().undo();
  }

  protected async cancelStart(): Promise<void> {
    const match = this.match();

    if (
      match &&
      (await this.confirmation.ask(`Скасувати початок матчу ${match.number}? Матч буде видалено.`, 'Видалити матч', true)) &&
      this.isUnchanged(match)
    ) {
      this.recorder().cancelStart();
    }
  }

  private isUnchanged(match: Match): boolean {
    const latest = this.latest();

    return (
      latest?.id === match.id &&
      latest.isFinished === match.isFinished &&
      latest.goals.length === match.goals.length
    );
  }

  protected move(memberId: string, teamId: string): void {
    this.recorder().move(memberId, teamId);
    this.closePanel();
  }

  protected handOver(memberId: string): void {
    this.recorder().handOver(memberId);
    this.closePanel();
  }

  protected closePanel(): void {
    this.panel.set(null);
    this.movingId.set(null);
  }

  protected async take(): Promise<void> {
    const takesOver = this.game().recording !== null;

    if (
      takesOver &&
      !(await this.confirmation.ask(
        `${this.recordingText()} Забрати запис? Дії, які не встигли надіслатися з того телефона, перегляне організатор.`,
        'Забрати'
      ))
    ) {
      return;
    }

    await this.context.change(() => this.api.takeRecording(this.game().id, takesOver));
  }
}
