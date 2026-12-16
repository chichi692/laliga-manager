import { badge, h, toast } from './dom.ts';
import { LEAGUES, TEAMS_BY_LEAGUE } from '../src/data/leagues.ts';
import { simulateDetailedMatch } from '../src/engine/match-sim.ts';
import type { MatchBoosts } from '../src/engine/match-sim.ts';
import { seededRandom } from '../src/domain/rng.ts';
import {
  aggregateBoosts,
  cardById,
  draftCards,
  opponentFor,
  runScore,
  shopStock,
} from '../src/domain/rogue.ts';
import type { RogueCard } from '../src/domain/rogue.ts';
import type { Player, Team } from '../src/domain/types.ts';

/**
 * Roguelike v2：路线选择 + 事件 + 商店 + 体能/士气 + 3 败出局 + Boss。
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

const ROGUE_KEY = 'laliga-manager-rogue-v2';
const ROGUE_LENGTH = 10;

type NodeKind = 'match' | 'event' | 'shop' | 'rest' | 'boss';

interface RogueNode {
  kind: NodeKind;
  label: string;
  description: string;
}

interface RogueRun {
  version: 2;
  teamId: string;
  seed: number;
  stage: number;
  wins: number;
  draws: number;
  losses: number;
  cards: string[];
  credits: number;
  stamina: number;
  morale: number;
  choices: RogueNode[];
  log: string[];
  /** 下一场的一次性加成（事件/赌博获得） */
  nextBoosts?: MatchBoosts;
  /** Boss 战结果，用于收尾判定 */
  bossResult?: 'win' | 'loss';
}

let run: RogueRun | null = null;
let screen: 'map' | 'stance' | 'event' | 'shop' | 'draft' | 'result' | 'end' = 'map';
let draft: RogueCard[] = [];
let shop: RogueCard[] = [];
let eventOptions: { label: string; hint: string; apply: () => void }[] = [];
let eventTitle = '';
let eventText = '';
let lastResult: { opponent: string; scored: number; conceded: number; home: boolean } | null = null;
let shopBought = new Set<string>();
let autoStanceDone = false;
let debugApplied = false;
const query = new URLSearchParams(location.search);

function clear(): void {
  app!.replaceChildren();
}

function loadRun(): RogueRun | null {
  try {
    const raw = localStorage.getItem(ROGUE_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as RogueRun;
    if (parsed.version !== 2 || !ctx.teamById.has(parsed.teamId) || parsed.stage > ROGUE_LENGTH) {
      return null;
    }
    return parsed;
  } catch {
    return null;
  }
}

function persistRun(): void {
  if (run) localStorage.setItem(ROGUE_KEY, JSON.stringify(run));
}

function addLog(line: string): void {
  if (!run) return;
  run.log.push(line);
  run.log = run.log.slice(-8);
  persistRun();
}

function clamp(value: number, min = 0, max = 100): number {
  return Math.max(min, Math.min(max, value));
}

function nodeChoices(stage: number, seed: number): RogueNode[] {
  if (stage >= ROGUE_LENGTH) {
    return [
      {
        kind: 'boss',
        label: '最终战 · 联赛最强',
        description: '赢下这场才算通关；输了还有一次机会，但三败直接出局。',
      },
    ];
  }

  const rand = seededRandom(`rogue-map:${seed}:${stage}`);
  const pool: NodeKind[] = ['match', 'match', 'event', 'shop', 'rest'];
  const picked: NodeKind[] = [];
  let guard = 0;
  while (picked.length < 2 && guard++ < 50) {
    const kind = pool[Math.floor(rand() * pool.length)];
    if (picked.includes(kind)) continue;
    picked.push(kind);
  }
  while (picked.length < 2) picked.push('match');

  return picked.map((kind) => {
    if (kind === 'match') {
      return { kind, label: '联赛对手', description: '正常比赛：胜则抽卡，平局拿少量资金，输球累计败场。' };
    }
    if (kind === 'event') {
      return { kind, label: '突发事件', description: '在场外做一次选择，可能影响体能、士气、资金或下一场。' };
    }
    if (kind === 'shop') {
      return { kind, label: '转会市场', description: '用资金买一张强化卡，或者花钱恢复体能。' };
    }
    return { kind, label: '休整日', description: '恢复体能和士气，但会消耗一个比赛日。' };
  });
}

export function renderRogueSetup(): void {
  clear();
  app!.append(
    h('div', { class: 'hero' }, [
      h('h1', { text: 'Roguelike 狂飙' }),
      h('p', { text: '10 个比赛日 · 选路线 · 赢球抽卡 · 输 3 场出局 · 第 10 场是 Boss' }),
    ]),
  );

  const existing = loadRun();
  if (existing) {
    const team = ctx.teamById.get(existing.teamId);
    app!.append(
      h('div', { class: 'card' }, [
        h('div', { class: 'card-title', text: '发现未完成的一局' }),
        h('div', {
          class: 'muted',
          text: `${team?.name ?? ''} · 第 ${existing.stage} / ${ROGUE_LENGTH} 天 · ${existing.wins} 胜 ${existing.losses} 负`,
        }),
        h('div', { class: 'controls' }, [
          h('button', {
            class: 'btn btn-primary',
            text: '继续',
            on: {
              click: () => {
                run = existing;
                chooseNodeSafely();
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
  let setupLeague = 'laliga';
  const renderTeams = (): void => {
    grid.replaceChildren();
    for (const team of [...(TEAMS_BY_LEAGUE[setupLeague] ?? [])].sort((a, b) => b.strength - a.strength)) {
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
  };

  for (const league of LEAGUES) {
    leagueTabs.append(
      h('button', {
        class: `tab${league.id === setupLeague ? ' active' : ''}`,
        text: league.short,
        on: {
          click: (event) => {
            setupLeague = league.id;
            for (const button of leagueTabs.children) button.classList.remove('active');
            (event.currentTarget as HTMLElement).classList.add('active');
            renderTeams();
          },
        },
      }),
    );
  }
  app!.append(leagueTabs);

  const grid = h('div', { class: 'team-grid' });
  app!.append(grid);
  renderTeams();

  app!.append(
    h('div', { class: 'controls' }, [
      h('button', { class: 'btn', text: '返回生涯模式', on: { click: () => ctx.renderSetup() } }),
    ]),
  );
}

export function startRogue(teamId: string): void {
  run = {
    version: 2,
    teamId,
    seed: Math.floor(Math.random() * 1_000_000_000),
    stage: 1,
    wins: 0,
    draws: 0,
    losses: 0,
    cards: [],
    credits: 60,
    stamina: 100,
    morale: 60,
    choices: nodeChoices(1, 0),
    log: ['赛季开始：你接手了一支需要证明自己的球队。'],
  };
  run.choices = nodeChoices(1, run.seed);
  screen = 'map';
  draft = [];
  lastResult = null;
  persistRun();
  renderRogueRun();
}

function chooseNodeSafely(): void {
  if (!run) return;
  if (!run.choices || run.choices.length === 0) {
    run.choices = nodeChoices(run.stage, run.seed);
  }
  screen = 'map';
  renderRogueRun();
}

function advanceStage(): void {
  if (!run) return;
  run.stage += 1;
  if (run.stage > ROGUE_LENGTH) {
    screen = 'end';
    persistRun();
    renderRogueRun();
    return;
  }
  run.choices = nodeChoices(run.stage, run.seed);
  screen = 'map';
  persistRun();
  renderRogueRun();
}

export function playRogueMatch(): void {
  if (!run) return;
  screen = 'stance';
  renderRogueRun();
}

function chooseNode(node: RogueNode): void {
  if (!run) return;
  if (node.kind === 'match' || node.kind === 'boss') {
    screen = 'stance';
    renderRogueRun();
    return;
  }
  if (node.kind === 'rest') {
    run.stamina = clamp(run.stamina + 28);
    run.morale = clamp(run.morale + 4);
    addLog('休整日：体能 +28，士气 +4。');
    advanceStage();
    return;
  }
  if (node.kind === 'shop') {
    shop = shopStock(seededRandom(`rogue-shop:${run.seed}:${run.stage}`));
    shopBought = new Set();
    screen = 'shop';
    renderRogueRun();
    return;
  }
  // event
  const event = buildEvent(run.stage, run.seed);
  eventTitle = event.title;
  eventText = event.text;
  eventOptions = event.options;
  screen = 'event';
  renderRogueRun();
}

interface RogueEvent {
  title: string;
  text: string;
  options: { label: string; hint: string; apply: () => void }[];
}

function buildEvent(stage: number, seed: number): RogueEvent {
  const events: RogueEvent[] = [
    {
      title: '球迷围堵训练场',
      text: '连续作战后球迷不满，要求球队加练。',
      options: [
        {
          label: '加练回应球迷',
          hint: '体能 −10，士气 +8',
          apply: () => {
            if (!run) return;
            run.stamina = clamp(run.stamina - 10);
            run.morale = clamp(run.morale + 8);
            addLog('事件：加练，体能 −10，士气 +8。');
          },
        },
        {
          label: '给球员放假',
          hint: '体能 +12，士气 −5',
          apply: () => {
            if (!run) return;
            run.stamina = clamp(run.stamina + 12);
            run.morale = clamp(run.morale - 5);
            addLog('事件：放假，体能 +12，士气 −5。');
          },
        },
      ],
    },
    {
      title: '赞助商追加奖金',
      text: '赞助商愿意追加奖金，但要球队配合商业活动。',
      options: [
        {
          label: '接受商业活动',
          hint: '资金 +35，士气 −4',
          apply: () => {
            if (!run) return;
            run.credits += 35;
            run.morale = clamp(run.morale - 4);
            addLog('事件：商业活动，资金 +35，士气 −4。');
          },
        },
        {
          label: '专注训练',
          hint: '士气 +6，体能 +4',
          apply: () => {
            if (!run) return;
            run.morale = clamp(run.morale + 6);
            run.stamina = clamp(run.stamina + 4);
            addLog('事件：专注训练，士气 +6，体能 +4。');
          },
        },
      ],
    },
    {
      title: '核心球员轻伤',
      text: '主力中场有些不适，队医建议谨慎处理。',
      options: [
        {
          label: '打封闭坚持',
          hint: '下一场进攻 +8%，体能 −8',
          apply: () => {
            if (!run) return;
            run.nextBoosts = { ...(run.nextBoosts ?? {}), chance: (run.nextBoosts?.chance ?? 1) * 1.08 };
            run.stamina = clamp(run.stamina - 8);
            addLog('事件：打封闭，下一场进攻 +8%，体能 −8。');
          },
        },
        {
          label: '轮休保护',
          hint: '体能 +10，下一场防守 −5%',
          apply: () => {
            if (!run) return;
            run.nextBoosts = { ...(run.nextBoosts ?? {}), defenseXg: (run.nextBoosts?.defenseXg ?? 1) * 1.05 };
            run.stamina = clamp(run.stamina + 10);
            addLog('事件：轮休，体能 +10，下一场防守 −5%。');
          },
        },
      ],
    },
    {
      title: '赌博经纪人',
      text: '一个经纪人提出借钱给你，条件是要在下一场承担风险。',
      options: [
        {
          label: '借 40 万',
          hint: '资金 +40，下一场对手 xG +12%',
          apply: () => {
            if (!run) return;
            run.credits += 40;
            run.nextBoosts = { ...(run.nextBoosts ?? {}), defenseXg: (run.nextBoosts?.defenseXg ?? 1) * 1.12 };
            addLog('事件：借入 40 万，下一场对手 xG +12%。');
          },
        },
        {
          label: '拒绝',
          hint: '士气 +3',
          apply: () => {
            if (!run) return;
            run.morale = clamp(run.morale + 3);
            addLog('事件：拒绝赌博，士气 +3。');
          },
        },
      ],
    },
  ];

  const rand = seededRandom(`rogue-event:${seed}:${stage}`);
  return events[Math.floor(rand() * events.length)];
}

function multiplyBoosts(base: MatchBoosts, extra: Partial<MatchBoosts>): MatchBoosts {
  const result: MatchBoosts = { ...base };
  for (const [key, value] of Object.entries(extra)) {
    const typed = key as keyof MatchBoosts;
    result[typed] = (result[typed] ?? 1) * (value as number);
  }
  return result;
}

function playMatch(stance: 'attack' | 'balanced' | 'defend'): void {
  if (!run) return;
  const team = ctx.teamById.get(run.teamId);
  if (!team) return;
  const leagueTeams = TEAMS_BY_LEAGUE[team.leagueId] ?? [];
  const boss = run.stage >= ROGUE_LENGTH;
  const opponent = opponentFor(run.stage, run.seed, leagueTeams, team.id, boss);
  const opponentTeam = ctx.teamById.get(opponent.teamId);
  if (!opponentTeam) return;

  const userIsHome = opponent.home;
  const homeId = userIsHome ? team.id : opponentTeam.id;
  const awayId = userIsHome ? opponentTeam.id : team.id;

  let boosts = aggregateBoosts(run.cards);
  if (stance === 'attack') {
    boosts = multiplyBoosts(boosts, { chance: 1.08, xg: 1.06, defenseXg: 1.1 });
    run.stamina = clamp(run.stamina - 14);
  } else if (stance === 'defend') {
    boosts = multiplyBoosts(boosts, { chance: 0.94, defenseXg: 0.88 });
    run.stamina = clamp(run.stamina - 8);
  } else {
    run.stamina = clamp(run.stamina - 10);
  }

  // 体能和士气影响表现
  if (run.stamina < 30) boosts = multiplyBoosts(boosts, { chance: 0.9, xg: 0.92 });
  else if (run.stamina < 60) boosts = multiplyBoosts(boosts, { chance: 0.96, xg: 0.97 });
  boosts = multiplyBoosts(boosts, { chance: 0.97 + run.morale / 1000 });

  if (run.nextBoosts) {
    boosts = multiplyBoosts(boosts, run.nextBoosts);
    run.nextBoosts = undefined;
  }

  const rand = seededRandom(`rogue-match:${run.seed}:${run.stage}:${stance}`);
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
  lastResult = { opponent: opponentTeam.short, scored, conceded, home: userIsHome };

  if (scored > conceded) {
    run.wins += 1;
    run.credits += boss ? 60 : 25;
    run.morale = clamp(run.morale + 6);
    addLog(`第 ${run.stage} 天：${userIsHome ? '主场' : '客场'} ${scored}-${conceded} 胜 ${opponentTeam.short}。`);
    if (boss) {
      run.bossResult = 'win';
      screen = 'end';
    } else {
      draft = draftCards(
        seededRandom(`rogue-draft:${run.seed}:${run.stage}`),
        run.cards,
        3,
        run.losses > 0 && seededRandom(`rogue-curse:${run.seed}:${run.stage}`)() < 0.35,
      );
      screen = 'result';
    }
  } else if (scored === conceded) {
    run.draws += 1;
    run.credits += 8;
    addLog(`第 ${run.stage} 天：${scored}-${conceded} 平 ${opponentTeam.short}。`);
    screen = 'result';
  } else {
    run.losses += 1;
    run.morale = clamp(run.morale - 8);
    addLog(`第 ${run.stage} 天：${scored}-${conceded} 负 ${opponentTeam.short}（${run.losses} 败）。`);
    if (boss) run.bossResult = 'loss';
    screen = run.losses >= 3 ? 'end' : 'result';
  }

  persistRun();
  renderRogueRun();
}

function finishDraft(card: RogueCard): void {
  if (!run) return;
  run.cards.push(card.id);
  addLog(`获得强化卡：${card.name}。`);
  draft = [];
  advanceStage();
}

export function renderRogueRun(): void {
  if (!run) {
    renderRogueSetup();
    return;
  }

  // 调试：&roguetest=event|shop|draft|end 直接看对应界面
  if (!debugApplied && query.get('roguetest')) {
    const test = query.get('roguetest');
    debugApplied = true;
    if (test === 'event') {
      const event = buildEvent(run.stage, run.seed);
      eventTitle = event.title;
      eventText = event.text;
      eventOptions = event.options;
      screen = 'event';
    } else if (test === 'shop') {
      shop = shopStock(seededRandom(`rogue-shop:${run.seed}:${run.stage}`));
      shopBought = new Set();
      screen = 'shop';
    } else if (test === 'draft') {
      draft = draftCards(seededRandom(`rogue-draft:${run.seed}:${run.stage}`), run.cards, 3, false);
      screen = 'draft';
    } else if (test === 'stance') {
      screen = 'stance';
    } else if (test === 'end') {
      run.losses = 3;
      screen = 'end';
    }
  }

  clear();
  const team = ctx.teamById.get(run.teamId);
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
          text: `Roguelike · 第 ${Math.min(run.stage, ROGUE_LENGTH)} / ${ROGUE_LENGTH} 天 · 资金 ${run.credits}万 · 体能 ${run.stamina} · 士气 ${run.morale}`,
        }),
      ]),
      h('div', { class: 'spacer' }),
      h('button', {
        class: 'btn btn-ghost btn-sm',
        text: '退出',
        on: {
          click: () => {
            persistRun();
            run = null;
            ctx.renderSetup();
          },
        },
      }),
    ]),
  );

  // 进度条
  const progress = h('div', { class: 'rogue-progress' });
  for (let i = 1; i <= ROGUE_LENGTH; i++) {
    progress.append(
      h('span', {
        class: `rogue-step${i < run.stage ? ' done' : ''}${i === run.stage ? ' current' : ''}${i === ROGUE_LENGTH ? ' boss' : ''}`,
        text: i === ROGUE_LENGTH ? 'Boss' : String(i),
      }),
    );
  }
  app!.append(progress);

  if (screen === 'end') {
    renderEnd(team);
    return;
  }
  if (screen === 'stance') {
    renderStance();
    return;
  }
  if (screen === 'event') {
    renderEvent();
    return;
  }
  if (screen === 'shop') {
    renderShop();
    return;
  }
  if (screen === 'result') {
    renderResult();
    return;
  }
  if (screen === 'draft') {
    renderDraft();
    return;
  }
  renderMap();
}

function renderMap(): void {
  if (!run) return;
  const cardBox = h('div', { class: 'card' }, [
    h('div', { class: 'card-title', text: `强化卡（${run.cards.length}）` }),
  ]);
  if (run.cards.length === 0) {
    cardBox.append(h('div', { class: 'muted small', text: '还没有卡片，赢球就能三选一。' }));
  } else {
    const row = h('div', { class: 'segmented', style: { flexWrap: 'wrap' } });
    for (const id of run.cards) {
      const card = cardById(id);
      row.append(h('span', { class: 'rogue-card-tag', text: card?.name ?? id }));
    }
    cardBox.append(row);
  }
  app!.append(cardBox);

  app!.append(h('div', { class: 'card-title', text: '选择今天的安排' }));
  const grid = h('div', { class: 'rogue-node-grid' });
  for (const node of run.choices) {
    grid.append(
      h('div', { class: 'rogue-node' }, [
        h('div', { class: 'rogue-node-title', text: node.label }),
        h('div', { class: 'muted small', text: node.description }),
        h('button', {
          class: 'btn btn-primary btn-sm',
          text: '进入',
          on: { click: () => chooseNode(node) },
        }),
      ]),
    );
  }
  app!.append(grid);

  if (run.log.length > 0) {
    const log = h('div', { class: 'card' }, [h('div', { class: 'card-title', text: '最近动态' })]);
    for (const line of run.log.slice(-5)) {
      log.append(h('div', { class: 'muted small', text: `· ${line}` }));
    }
    app!.append(log);
  }
}

function renderStance(): void {
  if (!run) return;
  const auto = query.get('stance');
  if (auto && !autoStanceDone && (auto === 'attack' || auto === 'balanced' || auto === 'defend')) {
    autoStanceDone = true;
    setTimeout(() => playMatch(auto), 60);
    return;
  }
  app!.append(h('div', { class: 'card-title', text: '赛前部署' }));
  app!.append(
    h('div', {
      class: 'muted small',
      text: '不同姿态影响体能消耗和攻防系数；体能低于 60 会开始掉状态。',
    }),
  );
  const row = h('div', { class: 'rogue-node-grid' });
  const options = [
    { id: 'attack' as const, label: '全线压上', desc: '进攻 +8%，防守 −10%，体能 −14' },
    { id: 'balanced' as const, label: '稳中求胜', desc: '不改变系数，体能 −10' },
    { id: 'defend' as const, label: '收缩防守', desc: '防守 +12%，进攻 −6%，体能 −8' },
  ];
  for (const option of options) {
    row.append(
      h('div', { class: 'rogue-node' }, [
        h('div', { class: 'rogue-node-title', text: option.label }),
        h('div', { class: 'muted small', text: option.desc }),
        h('button', {
          class: 'btn btn-primary btn-sm',
          text: '开打',
          on: { click: () => playMatch(option.id) },
        }),
      ]),
    );
  }
  app!.append(row);
  app!.append(
    h('div', { class: 'controls' }, [
      h('button', { class: 'btn', text: '返回', on: { click: () => { screen = 'map'; renderRogueRun(); } } }),
    ]),
  );
}

function renderEvent(): void {
  const box = h('div', { class: 'card' }, [
    h('div', { class: 'card-title', text: eventTitle }),
    h('div', { class: 'muted', text: eventText }),
  ]);
  for (const option of eventOptions) {
    box.append(
      h('button', {
        class: 'btn decision-btn',
        text: `${option.label}　${option.hint}`,
        on: {
          click: () => {
            option.apply();
            advanceStage();
          },
        },
      }),
    );
  }
  app!.append(box);
}

function renderShop(): void {
  if (!run) return;
  const box = h('div', { class: 'card' });
  box.append(h('div', { class: 'card-title', text: `转会市场 · 资金 ${run.credits} 万` }));
  for (const card of shop) {
    const bought = shopBought.has(card.id);
    const affordable = run.credits >= card.price;
    box.append(
      h('div', { class: 'contract-row' }, [
        h('span', { class: 'contract-name', text: card.name }),
        h('span', { class: 'muted small', text: `${card.description}${card.downside ? `；代价：${card.downside}` : ''}` }),
        h('span', { class: 'contract-fee', text: `${card.price} 万` }),
        h('button', {
          class: 'btn btn-sm',
          text: bought ? '已购买' : affordable ? '买下' : '资金不足',
          on: {
            click: () => {
              if (bought || !run || !affordable) return;
              run.credits -= card.price;
              run.cards.push(card.id);
              shopBought.add(card.id);
              addLog(`商店：买下 ${card.name}，花费 ${card.price} 万。`);
              renderRogueRun();
            },
          },
        }),
      ]),
    );
  }
  app!.append(box);
  app!.append(
    h('div', { class: 'controls' }, [
      h('button', {
        class: 'btn',
        text: `恢复体能（25 万，+30 体能）`,
        on: {
          click: () => {
            if (!run || run.credits < 25) {
              toast('资金不足');
              return;
            }
            run.credits -= 25;
            run.stamina = clamp(run.stamina + 30);
            addLog('商店：恢复体能，花费 25 万。');
            renderRogueRun();
          },
        },
      }),
      h('button', { class: 'btn btn-primary', text: '离开市场', on: { click: () => advanceStage() } }),
    ]),
  );
}

function renderResult(): void {
  if (!run || !lastResult) {
    renderMap();
    return;
  }
  const result = lastResult;
  app!.append(
    h('div', { class: 'final-banner' }, [
      h('div', { class: 'muted', text: result.home ? '主场' : '客场' }),
      h('div', { class: 'big', text: `${result.scored} - ${result.conceded} vs ${result.opponent}` }),
      h('div', {
        class: 'muted small',
        text: `当前 ${run.wins} 胜 ${run.draws} 平 ${run.losses} 负 · 体能 ${run.stamina} · 士气 ${run.morale}`,
      }),
    ]),
  );

  if (draft.length > 0) {
    app!.append(
      h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
        h('button', { class: 'btn btn-primary', text: '查看赢球奖励', on: { click: () => { screen = 'draft'; renderRogueRun(); } } }),
      ]),
    );
  } else {
    app!.append(
      h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
        h('button', { class: 'btn btn-primary', text: '继续', on: { click: () => advanceStage() } }),
      ]),
    );
  }
}

function renderDraft(): void {
  const box = h('div', { class: 'card' });
  box.append(h('div', { class: 'card-title', text: '赢球奖励：三选一（都有代价）' }));
  for (const card of draft) {
    box.append(
      h('button', {
        class: 'btn decision-btn',
        text: `${card.name}　${card.description}${card.downside ? `；代价：${card.downside}` : ''}`,
        on: { click: () => finishDraft(card) },
      }),
    );
  }
  app!.append(box);
}

function renderEnd(team: Team): void {
  if (!run) return;
  const won = run.bossResult === 'win';
  const wiped = run.losses >= 3;
  const score = runScore(run.wins, run.draws, Math.min(run.stage, ROGUE_LENGTH), run.credits);
  app!.append(
    h('div', { class: 'final-banner' }, [
      h('div', { class: 'muted', text: won ? '通关！' : wiped ? '三败出局' : 'Boss 战失利' }),
      h('div', { class: 'big', text: `${run.wins} 胜 ${run.draws} 平 ${run.losses} 负` }),
      h('div', { class: 'muted', text: `得分 ${score} · 止步第 ${Math.min(run.stage, ROGUE_LENGTH)} 天 · 资金 ${run.credits} 万 · 强化卡 ${run.cards.length} 张` }),
    ]),
  );
  app!.append(
    h('div', { class: 'controls', style: { justifyContent: 'center' } }, [
      h('button', {
        class: 'btn btn-primary',
        text: '再来一局',
        on: {
          click: () => {
            localStorage.removeItem(ROGUE_KEY);
            run = null;
            renderRogueSetup();
          },
        },
      }),
      h('button', {
        class: 'btn',
        text: '返回生涯模式',
        on: {
          click: () => {
            persistRun();
            run = null;
            ctx.renderSetup();
          },
        },
      }),
    ]),
  );
}
