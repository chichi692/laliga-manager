import { badge, h } from './dom.ts';
import { LEAGUES, TEAMS_BY_LEAGUE } from '../src/data/leagues.ts';
import { simulateDetailedMatch } from '../src/engine/match-sim.ts';
import { seededRandom } from '../src/domain/rng.ts';
import { ROGUE_CARDS, aggregateBoosts, draftCards, opponentFor } from '../src/domain/rogue.ts';
import type { RogueCard } from '../src/domain/rogue.ts';
import type { Player, Team } from '../src/domain/types.ts';

/**
 * Roguelike 模式：10 场一局，赢球三选一强化卡。
 * 独立存档，通过 configureRogue 注入球队/阵容与返回入口，避免和主存档耦合。
 */
interface RogueContext {
  teamById: Map<string, Team>;
  squad: (teamId: string) => Player[];
  renderSetup: () => void;
}

let ctx: RogueContext;

export function configureRogue(next: RogueContext): void {
  ctx = next;
}

const app = document.getElementById('app');
if (!app) throw new Error('缺少 #app');

const ROGUE_KEY = 'laliga-manager-rogue-v1';
const ROGUE_LENGTH = 10;

interface RogueState {
  version: number;
  teamId: string;
  seed: number;
  stage: number;
  wins: number;
  draws: number;
  losses: number;
  cards: string[];
  results: { stage: number; opponentId: string; scored: number; conceded: number }[];
}

let rogue: RogueState | null = null;
let rogueDraft: RogueCard[] = [];
let rogueSetupLeague = 'laliga';
let rogueLast: { opponent: string; scored: number; conceded: number; home: boolean } | null = null;

function clear(): void {
  app!.replaceChildren();
}

function loadRogue(): RogueState | null {
  try {
    const raw = localStorage.getItem(ROGUE_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as RogueState;
    if (!ctx.teamById.has(parsed.teamId) || parsed.stage >= ROGUE_LENGTH) return null;
    return parsed;
  } catch {
    return null;
  }
}

function persistRogue(): void {
  if (rogue) localStorage.setItem(ROGUE_KEY, JSON.stringify(rogue));
}

export function renderRogueSetup(): void {
  clear();
  app!.append(
    h('div', { class: 'hero' }, [
      h('h1', { text: 'Roguelike 狂飙' }),
      h('p', { text: '10 场一局 · 赢一场抽一张强化卡 · 卡片叠加' }),
    ]),
  );

  const existing = loadRogue();
  if (existing) {
    const team = ctx.teamById.get(existing.teamId);
    app!.append(
      h('div', { class: 'card' }, [
        h('div', { class: 'card-title', text: '发现未完成的一局' }),
        h('div', { class: 'muted', text: `${team?.name ?? ''} · 第 ${existing.stage + 1} / ${ROGUE_LENGTH} 场 · ${existing.wins} 胜` }),
        h('div', { class: 'controls' }, [
          h('button', {
            class: 'btn btn-primary',
            text: '继续',
            on: {
              click: () => {
                rogue = existing;
                rogueDraft = [];
                renderRogueRun();
              },
            },
          }),
          h('button', {
            class: 'btn',
            text: '放弃重开',
            on: {
              click: () => {
                localStorage.removeItem(ROGUE_KEY);
                renderRogueSetup();
              },
            },
          }),
        ]),
      ]),
    );
  }

  const leagueTabs = h('div', { class: 'tabs', style: { marginTop: '18px' } });
  for (const league of LEAGUES) {
    leagueTabs.append(
      h('button', {
        class: `tab${league.id === rogueSetupLeague ? ' active' : ''}`,
        text: league.short,
        on: {
          click: () => {
            rogueSetupLeague = league.id;
            renderRogueSetup();
          },
        },
      }),
    );
  }
  app!.append(leagueTabs);

  const grid = h('div', { class: 'team-grid' });
  for (const team of [...(TEAMS_BY_LEAGUE[rogueSetupLeague] ?? [])].sort((a, b) => b.strength - a.strength)) {
    const card = h('div', { class: 'team-card' }, [
      badge(team, 40),
      h('div', {}, [
        h('div', { class: 'name', text: team.name }),
        h('div', { class: 'muted small', text: `强度 ${team.strength}` }),
      ]),
    ]);
    card.addEventListener('click', () => startRogue(team.id));
    grid.append(card);
  }
  app!.append(grid);

  app!.append(
    h('div', { class: 'controls' }, [
      h('button', {
        class: 'btn',
        text: '返回生涯模式',
        on: {
          click: () => {
            rogue = null;
            ctx.renderSetup();
          },
        },
      }),
    ]),
  );
}

export function startRogue(teamId: string): void {
  rogue = {
    version: 1,
    teamId,
    seed: Math.floor(Math.random() * 1_000_000_000),
    stage: 0,
    wins: 0,
    draws: 0,
    losses: 0,
    cards: [],
    results: [],
  };
  rogueDraft = [];
  rogueLast = null;
  persistRogue();
  renderRogueRun();
}

export function playRogueMatch(): void {
  if (!rogue) return;
  const team = ctx.teamById.get(rogue.teamId);
  if (!team) return;
  const leagueTeams = TEAMS_BY_LEAGUE[team.leagueId] ?? [];
  const opponent = opponentFor(rogue.stage, rogue.seed, leagueTeams, team.id);
  const opponentTeam = ctx.teamById.get(opponent.teamId);
  if (!opponentTeam) return;

  const userIsHome = opponent.home;
  const homeId = userIsHome ? team.id : opponentTeam.id;
  const awayId = userIsHome ? opponentTeam.id : team.id;
  const boosts = aggregateBoosts(rogue.cards);
  const rand = seededRandom(`rogue-match:${rogue.seed}:${rogue.stage}`);

  const detail = simulateDetailedMatch(
    {
      teamId: homeId,
      teamName: ctx.teamById.get(homeId)?.name ?? homeId,
      players: ctx.squad(homeId),
      boosts: userIsHome ? boosts : undefined,
    },
    {
      teamId: awayId,
      teamName: ctx.teamById.get(awayId)?.name ?? awayId,
      players: ctx.squad(awayId),
      boosts: userIsHome ? undefined : boosts,
    },
    rand,
    false,
  );

  const scored = userIsHome ? detail.homeGoals : detail.awayGoals;
  const conceded = userIsHome ? detail.awayGoals : detail.homeGoals;
  rogue.results.push({ stage: rogue.stage, opponentId: opponentTeam.id, scored, conceded });
  rogueLast = { opponent: opponentTeam.short, scored, conceded, home: userIsHome };

  if (scored > conceded) {
    rogue.wins += 1;
    rogueDraft = draftCards(seededRandom(`rogue-draft:${rogue.seed}:${rogue.stage}`), rogue.cards);
  } else if (scored === conceded) {
    rogue.draws += 1;
  } else {
    rogue.losses += 1;
  }

  rogue.stage += 1;
  persistRogue();
  renderRogueRun();
}

export function renderRogueRun(): void {
  if (!rogue) {
    renderRogueSetup();
    return;
  }
  clear();

  const team = ctx.teamById.get(rogue.teamId);
  if (!team) {
    renderRogueSetup();
    return;
  }

  app!.append(
    h('div', { class: 'topbar' }, [
      badge(team, 40),
      h('div', {}, [
        h('div', { class: 'title', text: team.name }),
        h('div', {
          class: 'muted small',
          text: `Roguelike · 第 ${Math.min(rogue.stage + 1, ROGUE_LENGTH)} / ${ROGUE_LENGTH} 场 · ${rogue.wins} 胜 ${rogue.draws} 平 ${rogue.losses} 负`,
        }),
      ]),
      h('div', { class: 'spacer' }),
      h('button', {
        class: 'btn btn-ghost btn-sm',
        text: '退出',
        on: {
          click: () => {
            rogue = null;
            ctx.renderSetup();
          },
        },
      }),
    ]),
  );

  if (rogue.stage >= ROGUE_LENGTH) {
    app!.append(
      h('div', { class: 'final-banner' }, [
        h('div', { class: 'muted', text: '这一局结束' }),
        h('div', { class: 'big', text: `${rogue.wins} 胜 ${rogue.draws} 平 ${rogue.losses} 负` }),
        h('div', { class: 'muted', text: `拿到 ${rogue.cards.length} 张强化卡` }),
      ]),
    );
    app!.append(
      h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
        h('button', { class: 'btn btn-primary', text: '再来一局', on: { click: () => renderRogueSetup() } }),
        h('button', {
          class: 'btn',
          text: '返回生涯模式',
          on: {
            click: () => {
              rogue = null;
              ctx.renderSetup();
            },
          },
        }),
      ]),
    );
    return;
  }

  const cardBox = h('div', { class: 'card' }, [
    h('div', { class: 'card-title', text: `强化卡（${rogue.cards.length}）` }),
  ]);
  if (rogue.cards.length === 0) {
    cardBox.append(h('div', { class: 'muted small', text: '还没有卡片，赢下比赛就能抽。' }));
  } else {
    const row = h('div', { class: 'segmented', style: { flexWrap: 'wrap' } });
    for (const id of rogue.cards) {
      const card = ROGUE_CARDS.find((item) => item.id === id);
      row.append(h('span', { class: 'rogue-card-tag', text: `${card?.name ?? id}` }));
    }
    cardBox.append(row);
  }
  app!.append(cardBox);

  if (rogueLast) {
    app!.append(
      h('div', { class: 'muted small', style: { marginTop: '10px' } }, [
        h('span', {
          text: `上一场：${rogueLast.home ? '主场' : '客场'} vs ${rogueLast.opponent}，${rogueLast.scored} - ${rogueLast.conceded}`,
        }),
      ]),
    );
  }

  if (rogueDraft.length > 0) {
    const draftBox = h('div', { class: 'card decision-card' }, [
      h('div', { class: 'card-title', text: '赢球奖励：三选一' }),
    ]);
    for (const card of rogueDraft) {
      draftBox.append(
        h('button', {
          class: 'btn decision-btn',
          text: `${card.name}　${card.description}`,
          on: {
            click: () => {
              if (!rogue) return;
              rogue.cards.push(card.id);
              rogueDraft = [];
              persistRogue();
              renderRogueRun();
            },
          },
        }),
      );
    }
    app!.append(draftBox);
    return;
  }

  const leagueTeams = TEAMS_BY_LEAGUE[team.leagueId] ?? [];
  const opponent = opponentFor(rogue.stage, rogue.seed, leagueTeams, team.id);
  const opponentTeam = ctx.teamById.get(opponent.teamId);

  app!.append(
    h('div', { class: 'card' }, [
      h('div', { class: 'card-title', text: `第 ${rogue.stage + 1} 场 · ${opponent.home ? '主场' : '客场'}` }),
      h('div', { class: 'next-match' }, [
        h('div', { class: 'fixture' }, [
          badge(opponentTeam ?? team, 44),
          h('div', {}, [
            h('div', {
              text: `${opponent.home ? team.name : opponentTeam?.name} vs ${opponent.home ? opponentTeam?.name : team.name}`,
            }),
            h('div', { class: 'muted small', text: `对手强度 ${opponentTeam?.strength ?? '—'}` }),
          ]),
        ]),
        h('button', { class: 'btn btn-primary', text: '开打', on: { click: () => playRogueMatch() } }),
      ]),
    ]),
  );
}
