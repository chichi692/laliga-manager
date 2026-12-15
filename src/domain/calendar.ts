/**
 * 赛季日程：按五大联赛的真实节奏排。
 *
 * 规则：
 * - 各联赛有真实开赛/收官日期
 * - 国际比赛日、冬歇期跳过
 * - 周末档期不够时，插入周中补赛（一周双赛）
 * - 两场比赛间隔决定这一周的“恢复 / 训练”天数，直接影响体能
 */

export type WeekDayKind = 'match' | 'rest' | 'training';

interface LeagueCalendar {
  /** 首轮周末 */
  start: string;
  /** 收官日期（用于截断） */
  end: string;
  /** 跳过的周末（国际比赛日、冬歇期） */
  blocked: string[];
}

const INTERNATIONAL_BREAKS = ['2026-09-05', '2026-10-10', '2026-11-14', '2027-03-27'];

const CALENDARS: Record<string, LeagueCalendar> = {
  pl: {
    start: '2026-08-15',
    end: '2027-05-23',
    blocked: [...INTERNATIONAL_BREAKS],
  },
  laliga: {
    start: '2026-08-15',
    end: '2027-05-23',
    blocked: [...INTERNATIONAL_BREAKS, '2026-12-26', '2027-01-02'],
  },
  seriea: {
    start: '2026-08-22',
    end: '2027-05-23',
    blocked: [...INTERNATIONAL_BREAKS, '2026-12-26'],
  },
  bundesliga: {
    start: '2026-08-22',
    end: '2027-05-15',
    blocked: [...INTERNATIONAL_BREAKS, '2026-12-26', '2027-01-02', '2027-01-09'],
  },
  ligue1: {
    start: '2026-08-15',
    end: '2027-05-16',
    blocked: [...INTERNATIONAL_BREAKS, '2026-12-26', '2027-01-02'],
  },
};

function pad(value: number): string {
  return String(value).padStart(2, '0');
}

function toIso(date: Date): string {
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

const cache = new Map<string, Date[]>();

/** 生成一个联赛整个赛季的比赛日 */
export function matchdayDates(leagueId: string, rounds: number): Date[] {
  const key = `${leagueId}:${rounds}`;
  const cached = cache.get(key);
  if (cached) return cached;

  const calendar = CALENDARS[leagueId] ?? CALENDARS.laliga;
  const start = new Date(`${calendar.start}T00:00:00`);
  const end = new Date(`${calendar.end}T00:00:00`);
  const blocked = new Set(calendar.blocked);

  const weekends: Date[] = [];
  for (const cursor = new Date(start); cursor <= end; cursor.setDate(cursor.getDate() + 7)) {
    if (blocked.has(toIso(cursor))) continue;
    weekends.push(new Date(cursor));
  }

  const midweekCount = Math.max(0, rounds - weekends.length);
  const dates = [...weekends];

  if (midweekCount > 0) {
    const spacing = Math.max(1, Math.floor(weekends.length / (midweekCount + 1)));
    for (let i = 0; i < midweekCount; i++) {
      const anchor = weekends[Math.min(weekends.length - 1, spacing * (i + 1))];
      const midweek = new Date(anchor);
      midweek.setDate(midweek.getDate() + 4); // 周六之后的周三
      dates.push(midweek);
    }
  }

  dates.sort((a, b) => a.getTime() - b.getTime());
  const result = dates.slice(0, rounds);
  cache.set(key, result);
  return result;
}

const WEEKDAY = ['日', '一', '二', '三', '四', '五', '六'];

export function formatDate(date: Date): string {
  return `${date.getMonth() + 1}月${date.getDate()}日 周${WEEKDAY[date.getDay()]}`;
}

export function formatMatchday(leagueId: string, round: number, rounds: number): string {
  const date = matchdayDates(leagueId, rounds)[round];
  return date ? formatDate(date) : '';
}

/** 两轮之间隔几天 */
export function daysBetweenRounds(leagueId: string, fromRound: number, rounds: number): number {
  const dates = matchdayDates(leagueId, rounds);
  const current = dates[fromRound];
  const next = dates[fromRound + 1];
  if (!current || !next) return 7;
  return Math.round((next.getTime() - current.getTime()) / 86_400_000);
}

/** 根据两场比赛的间隔决定这一周怎么过 */
export function weekPlanForGap(gap: number): WeekDayKind[] {
  if (gap >= 6) return ['match', 'rest', 'rest', 'training', 'training', 'rest', 'rest'];
  if (gap === 5) return ['match', 'rest', 'training', 'training', 'rest'];
  if (gap === 4) return ['match', 'rest', 'training', 'rest'];
  return ['match', 'rest', 'rest'];
}

export const DAY_LABELS: Record<WeekDayKind, string> = {
  match: '比赛',
  rest: '恢复',
  training: '训练',
};
