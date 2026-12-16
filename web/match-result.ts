import { h } from './dom.ts';
import type { DetailedMatch, MatchConditions } from '../src/engine/match-sim.ts';
import type { Player } from '../src/domain/types.ts';

/**
 * 比赛结果页：技术统计、球员评分、赛后发布会、全场事件。
 * 通过 deps 注入存档读写，避免直接依赖主状态。
 */
export interface MatchResultDeps {
  teamId: string;
  seed: number;
  season: number;
  round: number;
  player: (id: string) => Player | undefined;
  squad: () => Player[];
  conditionsFor: (homeId: string, awayId: string) => MatchConditions;
  weatherLabel: (weather: MatchConditions['weather']) => string;
  refereeLabel: (referee: MatchConditions['referee']) => string;
  onRatings: (ratings: Record<string, number>, motm: string | null) => void;
  adjustMorale: (delta: number) => void;
  adjustFans: (delta: number) => void;
  persist: () => void;
  commitRound: (detail: DetailedMatch) => void;
}

function statRow(label: string, left: string | number, right: string | number): HTMLElement {
  return h('div', { class: 'stats-grid', style: { marginTop: '6px' } }, [
    h('div', { text: String(left), style: { textAlign: 'right', fontWeight: '650' } }),
    h('div', { class: 'label', text: label }),
    h('div', { text: String(right) }),
  ]);
}

function buildReplayList(detail: DetailedMatch): HTMLElement {
  const list = h('div', { class: 'timeline', style: { maxHeight: '300px' } });
  for (const event of detail.events) {
    if (!event.text) continue;
    const kind = event.type === 'goal' ? ' goal' : '';
    list.append(
      h('div', { class: `event${kind}`.trim() }, [
        h('div', { class: 'min', text: `${event.minute}'` }),
        h('div', { text: event.text }),
      ]),
    );
  }
  return list;
}

/** 最近一次评分选出的全场最佳，用于发布会提问 */
let lastMotmId: string | null = null;

/** 赛后评分：进球/助攻/零封/胜负 + 一点随机，评出全场最佳 */
function computeRatings(
  detail: DetailedMatch,
  deps: MatchResultDeps,
): { player: Player; rating: number; motm: boolean }[] {
  const userIsHome = detail.homeId === deps.teamId;
  const starters = userIsHome ? detail.lineups.home : detail.lineups.away;
  const userGoals = userIsHome ? detail.homeGoals : detail.awayGoals;
  const conceded = userIsHome ? detail.awayGoals : detail.homeGoals;
  const squad = deps.squad();

  const goals = new Map<string, number>();
  const assists = new Map<string, number>();
  for (const event of detail.events) {
    if (event.type !== 'goal' || event.teamId !== deps.teamId) continue;
    if (event.playerId) goals.set(event.playerId, (goals.get(event.playerId) ?? 0) + 1);
    if (event.assistId) assists.set(event.assistId, (assists.get(event.assistId) ?? 0) + 1);
  }

  const result = userGoals > conceded ? 1 : userGoals === conceded ? 0 : -1;
  const rows: { player: Player; rating: number; motm: boolean }[] = [];

  for (const id of starters) {
    const player = squad.find((item) => item.id === id) ?? deps.player(id);
    if (!player) continue;
    let rating = 6.4 + hashNoise(`${deps.seed}:${deps.season}:${deps.round}:${id}`);
    rating += (goals.get(id) ?? 0) * 0.9 + (assists.get(id) ?? 0) * 0.5;
    rating += result * 0.4;
    const defensive = player.position === 'GK' || ['CB', 'LB', 'RB', 'DM'].includes(player.position);
    if (defensive) rating += conceded === 0 ? 0.5 : -conceded * 0.12;
    rows.push({
      player,
      rating: Math.max(4, Math.min(10, Math.round(rating * 10) / 10)),
      motm: false,
    });
  }

  if (rows.length > 0) {
    const best = rows.reduce((a, b) => (b.rating > a.rating ? b : a));
    best.motm = true;
    lastMotmId = best.player.id;
    deps.onRatings(
      Object.fromEntries(rows.map((row) => [row.player.id, row.rating])),
      best.player.id,
    );
  }
  return rows;
}

/** 确定性小数（-0.3 ~ 0.3），用于评分扰动 */
function hashNoise(key: string): number {
  let hash = 7;
  for (const char of key) hash = (hash * 31 + char.charCodeAt(0)) % 997;
  return (hash / 997) * 0.6 - 0.3;
}

function renderPressConference(
  container: HTMLElement,
  detail: DetailedMatch,
  deps: MatchResultDeps,
): void {
  const userIsHome = detail.homeId === deps.teamId;
  const scored = userIsHome ? detail.homeGoals : detail.awayGoals;
  const conceded = userIsHome ? detail.awayGoals : detail.homeGoals;
  const outcome = scored > conceded ? 'win' : scored === conceded ? 'draw' : 'loss';
  const motm = lastMotmId ? deps.player(lastMotmId) : undefined;

  interface Talk {
    question: string;
    options: { label: string; morale: number; fans: number; reply: string }[];
  }

  const byOutcome: Record<string, Talk> = {
    win: {
      question: motm ? `这场胜利，你怎么评价${motm.name}的表现？` : '这场胜利的关键是什么？',
      options: [
        { label: '把功劳给球员', morale: 4, fans: 1, reply: '球员执行得很好，胜利属于更衣室。' },
        { label: '强调战术准备', morale: 1, fans: 3, reply: '我们赛前把对手研究透了，计划奏效。' },
        { label: '提醒别得意', morale: -1, fans: 1, reply: '一场球而已，下一场才是关键。' },
      ],
    },
    draw: {
      question: '只拿一分，问题出在哪？',
      options: [
        { label: '球员太疲劳', morale: 2, fans: -1, reply: '连续作战，体能确实到了极限。' },
        { label: '运气不在我们这边', morale: -1, fans: 2, reply: '机会都创造出来了，只是没进。' },
        { label: '责任在我', morale: 3, fans: 0, reply: '调整太慢，这是我的问题。' },
      ],
    },
    loss: {
      question: '输球之后，你想对球迷说什么？',
      options: [
        { label: '保护球员', morale: 3, fans: -2, reply: '球员已经拼尽全力，责任不在他们。' },
        { label: '公开批评表现', morale: -4, fans: 3, reply: '这种表现配不上这身球衣。' },
        { label: '向球迷道歉', morale: -1, fans: 4, reply: '对不起远道而来的球迷，我们会改。' },
      ],
    },
  };

  const talk = byOutcome[outcome];
  const card = h('div', { class: 'card', style: { marginTop: '12px' } }, [
    h('div', { class: 'card-title', text: '赛后新闻发布会' }),
  ]);
  card.append(h('div', { class: 'muted', text: talk.question }));

  for (const option of talk.options) {
    card.append(
      h('button', {
        class: 'btn decision-btn',
        text: `${option.label}　（士气 ${option.morale >= 0 ? '+' : ''}${option.morale} · 球迷 ${option.fans >= 0 ? '+' : ''}${option.fans}）`,
        on: {
          click: () => {
            deps.adjustMorale(option.morale);
            deps.adjustFans(option.fans);
            deps.persist();
            card.replaceChildren(
              h('div', { class: 'card-title', text: '赛后新闻发布会' }),
              h('div', { class: 'muted', text: `你：${option.reply}` }),
              h('div', { class: 'muted small', text: '发布会结束，球队已返回训练基地。' }),
            );
          },
        },
      }),
    );
  }
  container.append(card);
}

export function renderMatchResult(
  container: HTMLElement,
  detail: DetailedMatch,
  deps: MatchResultDeps,
): void {
  const s = detail.stats;
  const conditions = deps.conditionsFor(detail.homeId, detail.awayId);

  container.append(
    h('div', { class: 'card', style: { marginTop: '14px' } }, [
      h('div', { class: 'card-title', text: '技术统计' }),
      h('div', {
        class: 'muted small',
        text: `天气 ${deps.weatherLabel(conditions.weather)} · 裁判 ${deps.refereeLabel(conditions.referee)}`,
      }),
      statRow('控球率', `${s.possession[0]}%`, `${s.possession[1]}%`),
      statRow('射门', s.shots[0], s.shots[1]),
      statRow('射正', s.onTarget[0], s.onTarget[1]),
      statRow('xG', s.xg[0].toFixed(2), s.xg[1].toFixed(2)),
      statRow('角球', s.corners[0], s.corners[1]),
      statRow('扑救', s.saves[0], s.saves[1]),
      h('div', { style: { display: 'flex', justifyContent: 'center', gap: '8px', marginTop: '16px' } }, [
        h('button', {
          class: 'btn',
          text: '导出比赛数据',
          on: {
            click: () => {
              const blob = new Blob([JSON.stringify(detail, null, 2)], {
                type: 'application/json',
              });
              const url = URL.createObjectURL(blob);
              const link = document.createElement('a');
              link.href = url;
              link.download = `match-${detail.homeId}-${detail.awayId}.json`;
              link.click();
              URL.revokeObjectURL(url);
            },
          },
        }),
        h('button', {
          class: 'btn btn-primary',
          text: '回到俱乐部',
          on: { click: () => deps.commitRound(detail) },
        }),
      ]),
    ]),
  );

  const ratings = computeRatings(detail, deps);
  if (ratings.length > 0) {
    const ratingCard = h('div', { class: 'card', style: { marginTop: '12px' } }, [
      h('div', { class: 'card-title', text: '球员评分' }),
    ]);
    for (const row of [...ratings].sort((a, b) => b.rating - a.rating)) {
      ratingCard.append(
        h('div', { class: 'rating-row' }, [
          h('span', { class: 'rating-name', text: row.player.name }),
          h('span', { class: 'muted small', text: row.player.position }),
          row.motm ? h('span', { class: 'motm-tag', text: '全场最佳' }) : h('span'),
          h('span', {
            class: `rating-badge${row.rating >= 8 ? ' high' : row.rating < 6 ? ' low' : ''}`,
            text: row.rating.toFixed(1),
          }),
        ]),
      );
    }
    container.append(ratingCard);
  }

  renderPressConference(container, detail, deps);

  container.append(
    h('div', { class: 'card', style: { marginTop: '12px' } }, [
      h('div', { class: 'card-title', text: '全场事件' }),
      buildReplayList(detail),
    ]),
  );
}
