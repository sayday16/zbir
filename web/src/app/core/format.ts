import { GameMember } from './models';

const KYIV = 'Europe/Kiev';

const DATE_TIME = new Intl.DateTimeFormat('uk-UA', {
  timeZone: KYIV,
  weekday: 'long',
  day: 'numeric',
  month: 'long',
  hour: '2-digit',
  minute: '2-digit'
});

const MONTH = new Intl.DateTimeFormat('uk-UA', { timeZone: 'UTC', month: 'long' });

const TIME = new Intl.DateTimeFormat('uk-UA', { timeZone: KYIV, hour: '2-digit', minute: '2-digit' });

export function formatDateTime(value: string): string {
  return DATE_TIME.format(new Date(value));
}

export function formatTime(value: string): string {
  return TIME.format(new Date(value));
}

export function formatElapsed(milliseconds: number): string {
  const seconds = Math.floor(milliseconds / 1000);

  return `${Math.floor(seconds / 60)}:${`${seconds % 60}`.padStart(2, '0')}`;
}

export function parseElapsed(text: string): number | null {
  const parts = /^(\d{1,3}):([0-5]\d)$/.exec(text.trim());

  return parts ? (Number(parts[1]) * 60 + Number(parts[2])) * 1000 : null;
}

export function formatMonth(month: string): string {
  const name = MONTH.format(new Date(`${month}-01T00:00:00Z`));

  return `${name[0]!.toUpperCase()}${name.slice(1)} ${month.slice(0, 4)}`;
}

export function formatPlayTime(milliseconds: number): string {
  const minutes = Math.floor(milliseconds / 60_000);
  const hours = Math.floor(minutes / 60);

  return hours > 0 ? `${hours} год ${minutes % 60} хв` : `${minutes} хв`;
}

export function formatShare(part: number, total: number): string {
  return `${Math.round((part / total) * 100)}%`;
}

export function formatAverage(sum: number, count: number): string {
  return (sum / count).toFixed(1).replace('.', ',');
}

export function shortNames(members: Pick<GameMember, 'id' | 'name'>[]): Map<string, string> {
  const shortened = members.map(member => shorten(member.name));

  return new Map(
    members.map((member, index) => [
      member.id,
      shortened.filter(name => name === shortened[index]).length > 1 ? member.name : shortened[index]!
    ])
  );
}

export function sortByName(members: GameMember[]): GameMember[] {
  return [...members].sort((left, right) => left.name.localeCompare(right.name, 'uk'));
}

export function plural(count: number, one: string, few: string, many: string): string {
  const lastTwo = count % 100;
  const last = count % 10;

  if (last === 1 && lastTwo !== 11) {
    return `${count} ${one}`;
  }

  return last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14) ? `${count} ${few}` : `${count} ${many}`;
}

function shorten(name: string): string {
  const [first, ...rest] = name.split(' ');
  const last = rest.at(-1);

  return last ? `${first} ${last[0]}.` : name;
}
