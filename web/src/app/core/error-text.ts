import { ApiError } from './api';

const TEXTS: Record<string, string> = {
  actions_not_sent: 'Спершу мають надіслатися збережені дії. Перевір інтернет.',
  organizer_only: 'Це може робити лише організатор.',
  not_found: 'Гру не знайдено або ти не в списку гравців.',
  member_not_found: 'Гравця немає в групі.',
  team_not_found: 'Команду не знайдено.',
  team_count: 'Команд має бути від 2 до 4.',
  player_in_two_teams: 'Гравець не може бути у двох командах.',
  team_balance: 'Після переходу команди були б надто нерівні.',
  teams_in_use: 'Матчі вже були, тому кількість команд змінити не можна.',
  format_invalid: 'Такий формат гри неможливий.',
  format_locked: 'Матчі вже були, тому формат цієї гри змінити не можна.',
  game_not_started: 'Присутність підтверджують після початку гри.',
  match_not_found: 'Матч не знайдено.',
  match_in_progress: 'Спершу заверши поточний матч.',
  match_id_taken: 'Такий матч уже є.',
  time_out_of_range: 'Неправильний час.',
  rule_violation: 'Це суперечить правилам матчу.',
  not_latest_match: 'Змінити можна лише останній матч.',
  cannot_record: 'Записувати може організатор або гравець команди, яка сидить. Якщо команд дві, будь-який їхній гравець.',
  already_recording: 'Запис уже веде інша людина.',
  recording_not_found: 'Запис не знайдено.',
  month_invalid: 'Такого місяця немає.',
  proposal_locked: 'Матчі вже були, тому склади змінюють лише вручну.',
  too_few_players: 'Гравців менше, ніж команд.',
  voting_closed: 'Голосування зараз закрите.',
  voter_absent: 'Голосують лише ті, чию присутність підтвердив організатор.',
  candidate_absent: 'Голосувати можна лише за того, хто прийшов.',
  self_vote: 'За себе голосувати не можна.',
  action_id_reused: 'Номер дії вже використано.'
};

export function reasonText(code: string | null): string {
  return (code && TEXTS[code]) || 'Сервер не прийняв запит.';
}

export function errorText(error: unknown): string {
  if (!(error instanceof ApiError)) {
    return 'Немає інтернету. Спробуй ще раз.';
  }

  if (error.status === 401) {
    return 'Вхід застарів. Закрий застосунок і відкрий знову з чату з ботом.';
  }

  return error.isTemporary ? 'Сервер зараз не відповідає. Спробуй ще раз.' : reasonText(error.code);
}
