import { h } from './dom.ts';
import {
  DAY_LABELS,
  daysBetweenRounds,
  formatDate,
  matchdayDates,
  weekPlanForGap,
} from '../src/domain/calendar.ts';
import type { MatchResult, Player, TableRow, Team } from '../src/domain/types.ts';

/**
 * 只读的联赛视图：积分榜、赛程、日程、射手榜。
 * 通过 configureLeagueViews 注入存档数据，避免和主界面互相引用。
 */
interface LeagueViewsContext {
  teamById: Map<string, Team>;
  playerById: (id: string) => Player | undefined;
  teamName: (id: string) => string;
  schedule: (leagueId: string) => [string, string][][];
  results: () => MatchResult[];
  round: () => number;
  leagueId: () => string;
  leagueShort: () => string;
  myTeamId: () => string;
  trainingFocus: () => { label: string; description: string } | undefined;
}

let ctx: LeagueViewsContext;

export function configureLeagueViews(next: LeagueViewsContext): void {
  ctx = next;
}

function computeScorers(results: MatchResult[]): [string, number][] {
  const goals = new Map<string, number>();
  for (const match of results) {
    for (const scorer of match.scorers) {
      goals.set(scorer.playerId, (goals.get(scorer.playerId) ?? 0) + 1);
    }
  }
  return [...goals.entries()].sort((a, b) => b[1] - a[1]);
}

export function renderTableTab(panel: HTMLElement, table: TableRow[]): void {
  const wrap = h('div', { class: 'table-wrap' });
  const tbody = h('tbody');

  table.forEach((row, index) => {
    const team = ctx.teamById.get(row.teamId);
    const zone = index < 4 ? 'zone-ucl' : index < 6 ? 'zone-uel' : index >= 17 ? 'zone-rel' : '';
    const me = row.teamId === ctx.myTeamId() ? ' me' : '';
    const tr = h('tr', { class: `${zone}${me}`.trim() });
    tr.append(
      h('td', { text: String(index + 1) }),
      h('td', { text: team?.name ?? row.teamId }),
      h('td', { text: String(row.played) }),
      h('td', { text: String(row.won) }),
      h('td', { text: String(row.drawn) }),
      h('td', { text: String(row.lost) }),
      h('td', { text: String(row.goalsFor) }),
      h('td', { text: String(row.goalsAgainst) }),
      h('td', {
        text:
          row.goalsFor - row.goalsAgainst > 0
            ? `+${row.goalsFor - row.goalsAgainst}`
            : String(row.goalsFor - row.goalsAgainst),
      }),
      h('td', { text: String(row.points), style: { fontWeight: '700' } }),
    );
    tbody.append(tr);
  });

  wrap.append(
    h('table', {}, [
      h('thead', {}, [
        h('tr', {}, [
          h('th', { text: '#' }),
          h('th', { text: '球队' }),
          h('th', { text: '场' }),
          h('th', { text: '胜' }),
          h('th', { text: '平' }),
          h('th', { text: '负' }),
          h('th', { text: '进' }),
          h('th', { text: '失' }),
          h('th', { text: '净' }),
          h('th', { text: '分' }),
        ]),
      ]),
      tbody,
    ]),
  );
  panel.append(wrap);
  panel.append(
    h('div', { class: 'legend' }, [
      h('span', {}, [h('i', { style: { background: '#3b82f6' } }), '欧冠区']),
      h('span', {}, [h('i', { style: { background: '#f59e0b' } }), '欧联区']),
      h('span', {}, [h('i', { style: { background: '#ef4444' } }), '降级区']),
    ]),
  );
}

export function renderFixturesTab(panel: HTMLElement): void {
  const list = h('div', { class: 'fixtures' });
  const myId = ctx.myTeamId();
  const results = ctx.results();

  ctx.schedule(ctx.leagueId()).forEach((round, index) => {
    const fixture = round.find((pair) => pair[0] === myId || pair[1] === myId);
    if (!fixture) return;
    const result = results.find(
      (match) => match.homeId === fixture[0] && match.awayId === fixture[1],
    );
    const row = h('div', { class: 'fixture-row' });
    row.append(
      h('div', { class: 'round', text: `${index + 1} 轮` }),
      h('div', { class: 'home', text: ctx.teamName(fixture[0]) }),
      h('div', {
        class: `score${result ? '' : ' pending'}`,
        text: result ? `${result.homeGoals} - ${result.awayGoals}` : '未赛',
      }),
      h('div', { text: ctx.teamName(fixture[1]) }),
    );
    list.append(row);
  });

  panel.append(list);
}

export function renderScheduleTab(panel: HTMLElement): void {
  const schedule = ctx.schedule(ctx.leagueId());
  const myId = ctx.myTeamId();
  const results = ctx.results();
  const roundNow = ctx.round();
  const dates = matchdayDates(ctx.leagueId(), schedule.length);

  panel.append(h('div', { class: 'card-title', text: `赛季日程 · ${ctx.leagueShort()}` }));

  const list = h('div', { class: 'fixtures' });
  schedule.forEach((round, index) => {
    const fixture = round.find((pair) => pair[0] === myId || pair[1] === myId);
    if (!fixture) return;
    const result = results.find(
      (match) => match.homeId === fixture[0] && match.awayId === fixture[1],
    );
    const isNext = index === roundNow;
    const row = h('div', { class: `fixture-row schedule${isNext ? ' next' : ''}`.trim() });
    row.append(
      h('div', { class: 'round', text: `${index + 1} 轮` }),
      h('div', { class: 'schedule-date', text: dates[index] ? formatDate(dates[index]) : '' }),
      h('div', { class: 'home', text: ctx.teamName(fixture[0]) }),
      h('div', {
        class: `score${result ? '' : ' pending'}`,
        text: result ? `${result.homeGoals} - ${result.awayGoals}` : isNext ? '下一场' : '未赛',
      }),
      h('div', { text: ctx.teamName(fixture[1]) }),
    );
    list.append(row);
  });
  panel.append(list);

  const gap = roundNow < schedule.length ? daysBetweenRounds(ctx.leagueId(), roundNow, schedule.length) : 7;
  panel.append(h('div', { class: 'card-title', text: `本周节奏 · 距下一场 ${gap} 天` }));
  const plan = h('div', { class: 'day-plan' });
  for (const kind of weekPlanForGap(gap)) {
    plan.append(h('span', { class: `day-chip ${kind}`, text: DAY_LABELS[kind] }));
  }
  panel.append(plan);

  const focus = ctx.trainingFocus();
  panel.append(
    h('div', {
      class: 'muted small',
      text: `训练重点：${focus?.label ?? ''} · ${focus?.description ?? ''}`,
    }),
  );
}

export function renderScorersTab(panel: HTMLElement): void {
  const scorers = computeScorers(ctx.results()).slice(0, 20);
  if (scorers.length === 0) {
    panel.append(h('div', { class: 'muted', text: '还没有进球，先打一场吧。' }));
    return;
  }
  const wrap = h('div', { class: 'table-wrap' });
  const tbody = h('tbody');
  scorers.forEach(([playerId, goals], index) => {
    const player = ctx.playerById(playerId);
    const team = player ? ctx.teamById.get(player.teamId) : undefined;
    const tr = h('tr');
    tr.append(
      h('td', { text: String(index + 1) }),
      h('td', { text: player?.name ?? playerId }),
      h('td', { text: team?.short ?? '' }),
      h('td', { text: String(goals), style: { fontWeight: '700' } }),
    );
    tbody.append(tr);
  });
  wrap.append(
    h('table', {}, [
      h('thead', {}, [
        h('tr', {}, [
          h('th', { text: '#' }),
          h('th', { text: '球员' }),
          h('th', { text: '球队' }),
          h('th', { text: '进球' }),
        ]),
      ]),
      tbody,
    ]),
  );
  panel.append(wrap);
}
