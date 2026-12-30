import { Injectable, inject } from '@angular/core';
import {
  ActionsResponse,
  ChatSummary,
  GameState,
  GameSummary,
  GroupStatistics,
  GroupSummary,
  LateAction,
  MatchFormat,
  MatchReport,
  PlayedMatch,
  RecorderAction,
  TeamProposal
} from './models';
import { Telegram } from './telegram';

const TIMEOUT_MS = 15_000;
const OFFLINE_WORKER_STATUS = 504;

export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string | null
  ) {
    super(`${status} ${code ?? ''}`);
  }

  get isTemporary(): boolean {
    return this.status >= 500 || this.status === 408 || this.status === 429;
  }
}

export class NoConnectionError extends Error {}

@Injectable({ providedIn: 'root' })
export class Api {
  private readonly telegram = inject(Telegram);

  getGroups(): Promise<GroupSummary[]> {
    return this.send('GET', '/groups');
  }

  getGames(groupId: string): Promise<GameSummary[]> {
    return this.send('GET', `/groups/${groupId}/games`);
  }

  getStatistics(groupId: string, month: string | null): Promise<GroupStatistics> {
    return this.send('GET', `/groups/${groupId}/statistics${month ? `?month=${month}` : ''}`);
  }

  getChat(groupId: string): Promise<ChatSummary> {
    return this.send('GET', `/groups/${groupId}/chat`);
  }

  setGroupFormat(groupId: string, format: MatchFormat, teamCount: number): Promise<GroupSummary> {
    return this.send('PUT', `/groups/${groupId}/format`, { format, teamCount });
  }

  getGame(gameId: string): Promise<GameState> {
    return this.send('GET', `/games/${gameId}`);
  }

  setGameFormat(gameId: string, format: MatchFormat): Promise<GameState> {
    return this.send('PUT', `/games/${gameId}/format`, format);
  }

  setTeams(gameId: string, lineups: string[][]): Promise<GameState> {
    return this.send('PUT', `/games/${gameId}/teams`, { lineups });
  }

  proposeTeams(gameId: string, lineups: string[][]): Promise<TeamProposal> {
    return this.send('POST', `/games/${gameId}/teams/proposal`, { lineups });
  }

  confirmAttendance(gameId: string, memberIds: string[]): Promise<GameState> {
    return this.send('POST', `/games/${gameId}/attendance`, { memberIds });
  }

  revokeAttendance(gameId: string, memberId: string): Promise<GameState> {
    return this.send('DELETE', `/games/${gameId}/attendance/${memberId}`);
  }

  voteForPlayer(gameId: string, candidateId: string): Promise<GameState> {
    return this.send('PUT', `/games/${gameId}/player-vote`, { candidateId });
  }

  addMatch(gameId: string, match: PlayedMatch): Promise<GameState> {
    return this.send('POST', `/games/${gameId}/matches`, match);
  }

  correctMatch(gameId: string, matchId: string, report: MatchReport): Promise<GameState> {
    return this.send('PUT', `/games/${gameId}/matches/${matchId}`, report);
  }

  takeRecording(gameId: string, takesOver: boolean): Promise<GameState> {
    return this.send('POST', `/games/${gameId}/recording`, { takesOver });
  }

  sendActions(gameId: string, sessionId: string, actions: RecorderAction[]): Promise<ActionsResponse> {
    return this.send('POST', `/games/${gameId}/recording/${sessionId}/actions`, { actions });
  }

  getLateActions(gameId: string): Promise<LateAction[]> {
    return this.send('GET', `/games/${gameId}/late-actions`);
  }

  reviewLateAction(gameId: string, actionId: string): Promise<GameState> {
    return this.send('POST', `/games/${gameId}/late-actions/${actionId}/review`);
  }

  private async send<T>(method: string, path: string, body?: unknown): Promise<T> {
    const response = await this.request(method, path, body);
    const content = await this.read(response);

    if (response.status === OFFLINE_WORKER_STATUS) {
      throw new NoConnectionError();
    }

    if (!response.ok) {
      const code = (content as { code?: unknown } | null)?.code;
      throw new ApiError(response.status, typeof code === 'string' ? code : null);
    }

    if (content === null) {
      throw new NoConnectionError();
    }

    return content as T;
  }

  private async request(method: string, path: string, body: unknown): Promise<Response> {
    const headers: Record<string, string> = {
      Authorization: `tma ${this.telegram.initData}`,
      'ngrok-skip-browser-warning': 'true'
    };

    if (body !== undefined) {
      headers['Content-Type'] = 'application/json';
    }

    try {
      return await fetch(`/api${path}`, {
        method,
        headers,
        body: body === undefined ? undefined : JSON.stringify(body),
        signal: AbortSignal.timeout(TIMEOUT_MS)
      });
    } catch {
      throw new NoConnectionError();
    }
  }

  private async read(response: Response): Promise<unknown> {
    try {
      return await response.json();
    } catch {
      return null;
    }
  }
}
