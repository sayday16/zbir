import { formatElapsed, formatTime } from '../core/format';
import { RecorderAction } from '../core/models';
import { GameContext } from './game-context';

export function actionText(action: RecorderAction, context: GameContext): string {
  switch (action.type) {
    case 'startMatch':
      return `Початок: команда ${context.teamNumber(action.firstTeamId)} і команда ${context.teamNumber(action.secondTeamId)}`;
    case 'cancelMatch':
      return `Скасовано початок${matchText(action.matchId, context)}`;
    case 'scoreGoal':
      return `Гол ${formatElapsed(action.elapsedMs)}: ${context.nameOf(action.memberId)}${matchText(action.matchId, context)}`;
    case 'undoGoal':
      return `Скасовано останній гол${matchText(action.matchId, context)}`;
    case 'substitute':
      return `Заміна ${formatElapsed(action.elapsedMs)}: ${context.nameOf(action.inMemberId)} замість ${context.nameOf(action.outMemberId)}${matchText(action.matchId, context)}`;
    case 'undoSubstitution':
      return `Скасовано останню заміну${matchText(action.matchId, context)}`;
    case 'pauseMatch':
      return `Пауза о ${formatTime(action.pausedAt)}${matchText(action.matchId, context)}`;
    case 'resumeMatch':
      return `Продовжено о ${formatTime(action.resumedAt)}${matchText(action.matchId, context)}`;
    case 'finishByTime':
      return `Кінець за часом${matchText(action.matchId, context)}`;
    case 'movePlayer':
      return `Перехід: ${context.nameOf(action.memberId)} у команду ${context.teamNumber(action.teamId)}`;
    case 'handOver':
      return `Передавання запису: ${context.fullNameOf(action.memberId)}`;
  }
}

function matchText(matchId: string, context: GameContext): string {
  const match = context.game().matches.find(other => other.id === matchId);

  return match ? `, матч ${match.number}` : ', матчу немає на сервері';
}
