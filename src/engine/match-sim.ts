import type {
  DetailedMatch,
  MatchEvent,
  MatchScene,
  MatchStats,
  Player,
  PitchPoint,
  Position,
  ScenePlayer,
} from '../domain/types.ts';
import { clamp } from '../domain/rng.ts';
import { pickBestXI, rateXI } from './match.ts';
import { positionFit } from '../data/positions.ts';
import { DEFAULT_TACTICS, FORMATIONS, tacticalModifiers } from '../domain/tactics.ts';
import type { TacticalModifiers, Tactics } from '../domain/tactics.ts';
import {
  cardText,
  cornerText,
  fulltimeText,
  goalText,
  halftimeText,
  kickoffText,
  missText,
  saveText,
} from './commentary.ts';
import type { AttackKind, ShotContext } from './commentary.ts';

/**
 * 事件化比赛引擎。
 *
 * 把比赛拆成“每分钟一次进攻判定”，而不是直接掷一个比分：
 *   控球权 → 是否形成机会 → 机会类型 → 射门质量(xG) → 进球/扑救/偏出
 *
 * M3 起改为“可分段推进”的状态机：
 *   createMatch → playMinutes(45) → 中场换人 → playMinutes(90) → finishMatch
 * 这样半场调整才能真的改变下半场。
 */

export interface SimTeam {
  teamId: string;
  teamName: string;
  players: Player[];
  tactics?: Tactics;
  /** 指定首发（11 个球员 id，按阵型槽位顺序）；不传则自动选最强阵容 */
  lineup?: string[];
  /** 针对性备战带来的加成（只对玩家球队有效） */
  boosts?: MatchBoosts;
  /** 球迷支持度 0-100，只影响主场 */
  support?: number;
}

/** 针对指令命中弱点后的加成 */
export interface MatchBoosts {
  chance?: number;
  crossWeight?: number;
  throughXg?: number;
  longshotXg?: number;
  counterXg?: number;
  /** 所有射门质量倍率 */
  xg?: number;
  /** 对手射门质量倍率（防守类加成） */
  defenseXg?: number;
}

interface SideState {
  team: SimTeam;
  tactics: Tactics;
  mods: TacticalModifiers;
  rating: ReturnType<typeof rateXI>;
  xi: Player[];
  boosts: MatchBoosts;
  isHome: boolean;
  goals: number;
  shots: number;
  onTarget: number;
  xg: number;
  corners: number;
  cards: number;
  saves: number;
  /** 已经被换下场的球员（不能再次上场） */
  subbedOff: string[];
  /** 已用换人名额 */
  subsUsed: number;
}

export type DecisionChoice = 'hold' | 'press' | 'offside' | 'normal' | 'power' | 'placed';

export interface DecisionOption {
  id: DecisionChoice;
  label: string;
  description: string;
}

export interface PendingDecision {
  minute: number;
  attackerIndex: 0 | 1;
  kind: AttackKind;
  xg: number;
  side: 'attack' | 'defend';
  shooterId: string;
  assistId?: string;
  keeperId: string;
  shooterName: string;
  attackerName: string;
}

export type Weather = 'clear' | 'rain' | 'wind' | 'hot';
export type Referee = 'lenient' | 'normal' | 'strict';

export interface MatchConditions {
  weather: Weather;
  referee: Referee;
}

export interface MatchState {
  sides: [SideState, SideState];
  events: MatchEvent[];
  homeShare: number;
  lastMinute: number;
  minute: number;
  detailed: boolean;
  finished: boolean;
  rand: () => number;
  conditions: MatchConditions;
  /** 玩家控制的球队；设置后关键机会会暂停等待指挥 */
  controlledTeamId?: string;
  /** 本场剩余指挥点 */
  decisionsLeft: number;
  /** 每个关键机会触发指挥的概率 */
  decisionRate: number;
  /** 等待玩家选择的临场指挥 */
  pending?: PendingDecision;
  /** 中场事件是否已经写过 */
  halftimeDone: boolean;
}

const BASE_CHANCE = 0.245;
const CLAMP_MIN = 0.08;
const CLAMP_MAX = 0.55;

const BASE_XG: Record<AttackKind, number> = {
  counter: 0.22,
  through: 0.17,
  cross: 0.11,
  longshot: 0.05,
  setpiece: 0.12,
  penalty: 0.76,
};

function weightedPick<T>(rand: () => number, items: { item: T; weight: number }[]): T {
  const total = items.reduce((sum, entry) => sum + entry.weight, 0);
  let ticket = rand() * total;
  for (const entry of items) {
    ticket -= entry.weight;
    if (ticket <= 0) return entry.item;
  }
  return items[items.length - 1].item;
}

function scoringWeight(player: Player): number {
  const bonus: Record<Position, number> = {
    GK: 0,
    CB: 0.15,
    LB: 0.2,
    RB: 0.2,
    DM: 0.35,
    CM: 0.8,
    AM: 1.4,
    LW: 1.8,
    RW: 1.8,
    ST: 3,
  };
  const a = player.attributes;
  return (a.finishing + a.positioning * 0.5 + a.technique * 0.2) * bonus[player.position];
}

function assistWeight(player: Player): number {
  const bonus: Record<Position, number> = {
    GK: 0,
    CB: 0.25,
    LB: 0.6,
    RB: 0.6,
    DM: 0.7,
    CM: 1.5,
    AM: 1.6,
    LW: 1.3,
    RW: 1.3,
    ST: 0.8,
  };
  const a = player.attributes;
  return (a.passing * 0.6 + a.vision * 0.4) * bonus[player.position];
}

function pickShooter(xi: Player[], rand: () => number): Player {
  const candidates = xi
    .filter((player) => player.position !== 'GK')
    .map((player) => ({ item: player, weight: scoringWeight(player) }));
  return weightedPick(rand, candidates);
}

function pickAssist(xi: Player[], rand: () => number, excludeId: string): Player {
  const candidates = xi
    .filter((player) => player.position !== 'GK' && player.id !== excludeId)
    .map((player) => ({ item: player, weight: assistWeight(player) }));
  return weightedPick(rand, candidates);
}

function keeperOf(xi: Player[]): Player {
  return xi.find((player) => player.position === 'GK') ?? xi[xi.length - 1];
}

/** 解析首发：优先用玩家指定的名单，缺人时用最优球员补齐。 */
function resolveXI(players: Player[], slots: Position[], lineupIds?: string[]): Player[] {
  if (!lineupIds || lineupIds.length === 0) return pickBestXI(players, slots);

  const byId = new Map(players.map((player) => [player.id, player] as [string, Player]));
  const chosen: Player[] = [];
  const used = new Set<string>();

  for (const id of lineupIds) {
    const player = byId.get(id);
    if (player && !used.has(id)) {
      chosen.push(player);
      used.add(id);
    }
  }

  if (chosen.length >= slots.length) return chosen.slice(0, slots.length);

  for (const slot of slots.slice(chosen.length)) {
    let best: Player | null = null;
    let bestScore = -1;
    for (const player of players) {
      if (used.has(player.id)) continue;
      const score = player.overall * positionFit(slot, player.position);
      if (score > bestScore) {
        bestScore = score;
        best = player;
      }
    }
    if (best) {
      chosen.push(best);
      used.add(best.id);
    }
  }

  return chosen;
}

/* ------------------------------------------------------------------ */
/* 2D 镜头：按进攻类型摆点位                                           */
/* ------------------------------------------------------------------ */

interface SceneTemplate {
  path: PitchPoint[];
  attackers: PitchPoint[];
  defenders: PitchPoint[];
}

const SCENE_TEMPLATES: Record<AttackKind, SceneTemplate> = {
  counter: {
    path: [
      { x: 0.32, y: 0.56 },
      { x: 0.54, y: 0.46 },
      { x: 0.76, y: 0.42 },
      { x: 0.9, y: 0.48 },
    ],
    attackers: [
      { x: 0.36, y: 0.58 },
      { x: 0.56, y: 0.44 },
      { x: 0.74, y: 0.38 },
      { x: 0.86, y: 0.6 },
      { x: 0.68, y: 0.62 },
    ],
    defenders: [
      { x: 0.62, y: 0.52 },
      { x: 0.72, y: 0.46 },
      { x: 0.82, y: 0.38 },
      { x: 0.86, y: 0.58 },
    ],
  },
  through: {
    path: [
      { x: 0.4, y: 0.62 },
      { x: 0.62, y: 0.52 },
      { x: 0.82, y: 0.46 },
    ],
    attackers: [
      { x: 0.4, y: 0.62 },
      { x: 0.82, y: 0.46 },
      { x: 0.7, y: 0.7 },
      { x: 0.9, y: 0.62 },
      { x: 0.6, y: 0.36 },
    ],
    defenders: [
      { x: 0.58, y: 0.5 },
      { x: 0.7, y: 0.42 },
      { x: 0.78, y: 0.56 },
      { x: 0.86, y: 0.36 },
    ],
  },
  cross: {
    path: [
      { x: 0.82, y: 0.16 },
      { x: 0.87, y: 0.34 },
      { x: 0.85, y: 0.5 },
    ],
    attackers: [
      { x: 0.82, y: 0.16 },
      { x: 0.84, y: 0.5 },
      { x: 0.88, y: 0.44 },
      { x: 0.9, y: 0.58 },
      { x: 0.72, y: 0.4 },
    ],
    defenders: [
      { x: 0.8, y: 0.46 },
      { x: 0.86, y: 0.54 },
      { x: 0.9, y: 0.42 },
      { x: 0.76, y: 0.58 },
    ],
  },
  longshot: {
    path: [
      { x: 0.48, y: 0.5 },
      { x: 0.68, y: 0.56 },
      { x: 0.76, y: 0.5 },
    ],
    attackers: [
      { x: 0.76, y: 0.5 },
      { x: 0.9, y: 0.42 },
      { x: 0.88, y: 0.6 },
      { x: 0.62, y: 0.4 },
      { x: 0.58, y: 0.66 },
    ],
    defenders: [
      { x: 0.7, y: 0.46 },
      { x: 0.78, y: 0.58 },
      { x: 0.84, y: 0.4 },
      { x: 0.86, y: 0.62 },
    ],
  },
  setpiece: {
    path: [
      { x: 0.96, y: 0.14 },
      { x: 0.9, y: 0.36 },
      { x: 0.86, y: 0.5 },
    ],
    attackers: [
      { x: 0.86, y: 0.5 },
      { x: 0.9, y: 0.42 },
      { x: 0.88, y: 0.58 },
      { x: 0.82, y: 0.38 },
      { x: 0.8, y: 0.62 },
    ],
    defenders: [
      { x: 0.84, y: 0.44 },
      { x: 0.9, y: 0.54 },
      { x: 0.86, y: 0.62 },
      { x: 0.78, y: 0.5 },
    ],
  },
};

function buildScene(
  kind: AttackKind,
  rand: () => number,
  attackerTeamId: string,
  defenderTeamId: string,
): MatchScene {
  const template = SCENE_TEMPLATES[kind];
  const jitter = (): number => (rand() - 0.5) * 0.05;
  const clampPoint = (point: PitchPoint): PitchPoint => ({
    x: clamp(point.x + jitter(), 0.04, 0.96),
    y: clamp(point.y + jitter(), 0.04, 0.96),
  });

  const ballPath = template.path.map(clampPoint);
  const players: ScenePlayer[] = [];
  for (const point of template.attackers) {
    const placed = clampPoint(point);
    players.push({ teamId: attackerTeamId, role: 'attacker', x: placed.x, y: placed.y });
  }
  for (const point of template.defenders) {
    const placed = clampPoint(point);
    players.push({ teamId: defenderTeamId, role: 'defender', x: placed.x, y: placed.y });
  }
  const keeperPoint = clampPoint({ x: 0.95, y: 0.5 });
  players.push({ teamId: defenderTeamId, role: 'keeper', x: keeperPoint.x, y: keeperPoint.y });

  return { kind, ballPath, players, shot: ballPath[ballPath.length - 1] };
}

/* ------------------------------------------------------------------ */
/* 状态机                                                              */
/* ------------------------------------------------------------------ */

function controlShare(sides: [SideState, SideState]): number {
  const home = sides[0].rating.control * 1.03;
  const away = sides[1].rating.control;
  return home / (home + away);
}

/** 从指定局面开始比赛（情景挑战用） */
export interface MatchSetup {
  /** 起始分钟，默认 0 */
  minute?: number;
  homeGoals?: number;
  awayGoals?: number;
  /** 该队被罚下 1 人（自动挑一名中卫） */
  sentOffTeamId?: string;
}

export function createMatch(
  home: SimTeam,
  away: SimTeam,
  rand: () => number,
  detailed = true,
  controlledTeamId?: string,
  decisionRate = 0.35,
  setup?: MatchSetup,
  conditions: MatchConditions = { weather: 'clear', referee: 'normal' },
): MatchState {
  const homeTactics = home.tactics ?? DEFAULT_TACTICS;
  const awayTactics = away.tactics ?? DEFAULT_TACTICS;
  const homeXI = resolveXI(home.players, FORMATIONS[homeTactics.formation].slots, home.lineup);
  const awayXI = resolveXI(away.players, FORMATIONS[awayTactics.formation].slots, away.lineup);

  const sides: [SideState, SideState] = [
    {
      team: home,
      tactics: homeTactics,
      mods: tacticalModifiers(homeTactics),
      rating: rateXI(homeXI, homeTactics),
      xi: homeXI,
      boosts: home.boosts ?? {},
      isHome: true,
      goals: 0,
      shots: 0,
      onTarget: 0,
      xg: 0,
      corners: 0,
      cards: 0,
      saves: 0,
      subbedOff: [],
      subsUsed: 0,
    },
    {
      team: away,
      tactics: awayTactics,
      mods: tacticalModifiers(awayTactics),
      rating: rateXI(awayXI, awayTactics),
      xi: awayXI,
      boosts: away.boosts ?? {},
      isHome: false,
      goals: 0,
      shots: 0,
      onTarget: 0,
      xg: 0,
      corners: 0,
      cards: 0,
      saves: 0,
      subbedOff: [],
      subsUsed: 0,
    },
  ];

  const state: MatchState = {
    sides,
    events: [],
    homeShare: controlShare(sides),
    lastMinute: 90 + Math.floor(rand() * 5),
    minute: setup?.minute ?? 0,
    detailed,
    finished: false,
    rand,
    conditions,
    controlledTeamId,
    decisionsLeft: controlledTeamId ? 5 : 0,
    decisionRate,
    halftimeDone: (setup?.minute ?? 0) >= 45,
  };

  // 残局比分
  if (setup?.homeGoals !== undefined) sides[0].goals = setup.homeGoals;
  if (setup?.awayGoals !== undefined) sides[1].goals = setup.awayGoals;

  // 红牌：从该队首发里拿掉一名中卫并重算评分
  if (setup?.sentOffTeamId) {
    const side = sides.find((item) => item.team.teamId === setup.sentOffTeamId);
    if (side) {
      const victim =
        side.xi.find((player) => player.position === 'CB') ??
        side.xi.find((player) => player.position !== 'GK');
      if (victim) {
        side.xi = side.xi.filter((player) => player.id !== victim.id);
        side.rating = rateXI(side.xi, side.tactics);
        state.homeShare = controlShare(sides);
      }
    }
  }

  if (!setup?.minute) {
    pushEvent(state, { minute: 1, type: 'kickoff', text: kickoffText(home.teamName, away.teamName) });
  }
  return state;
}

function pushEvent(state: MatchState, event: MatchEvent): void {
  // 进球和牌面信息在批量模拟时也要保留：积分榜/射手榜/停赛都依赖它们
  if (
    state.detailed ||
    event.type === 'goal' ||
    event.type === 'substitution' ||
    event.type === 'card' ||
    event.type === 'injury' ||
    event.type === 'red' ||
    event.type === 'var'
  ) {
    state.events.push(event);
  }
}

function simulateMinute(state: MatchState, minute: number, rand: () => number): void {
  const { sides, homeShare } = state;

  // 黄牌（裁判尺度影响出牌频率）
  const cardRate =
    0.016 *
    (state.conditions.referee === 'strict'
      ? 1.6
      : state.conditions.referee === 'lenient'
        ? 0.6
        : 1);
  if (rand() < cardRate) {
    const side = sides[rand() < homeShare ? 0 : 1];
    const offender = weightedPick(
      rand,
      side.xi
        .filter((player) => player.position !== 'GK')
        .map((player) => ({
          item: player,
          weight: player.position === 'CB' || player.position === 'DM' ? 3 : 1,
        })),
    );
    side.cards += 1;
    pushEvent(state, {
      minute,
      type: 'card',
      teamId: side.team.teamId,
      playerId: offender.id,
      text: state.detailed ? cardText(offender.name, rand) : undefined,
    });
  }

  // 伤病：球员带伤坚持，球队攻防系数略微下降
  if (rand() < 0.0012) {
    const side = sides[rand() < homeShare ? 0 : 1];
    if (side.xi.length > 0) {
      const player = side.xi[Math.floor(rand() * side.xi.length)];
      side.boosts.xg = (side.boosts.xg ?? 1) * 0.97;
      side.boosts.defenseXg = (side.boosts.defenseXg ?? 1) * 1.02;
      pushEvent(state, {
        minute,
        type: 'injury',
        teamId: side.team.teamId,
        playerId: player.id,
        text: state.detailed ? `${player.name} 受伤倒地，咬牙坚持比赛。` : undefined,
      });
    }
  }

  // 红牌：直接少打一人，重算球队评分
  if (rand() < 0.0006) {
    const side = sides[rand() < homeShare ? 0 : 1];
    const candidates = side.xi.filter((player) => player.position !== 'GK');
    if (candidates.length > 0 && side.xi.length > 8) {
      const player = candidates[Math.floor(rand() * candidates.length)];
      side.xi = side.xi.filter((item) => item.id !== player.id);
      side.cards += 1;
      side.rating = rateXI(side.xi, side.tactics);
      state.homeShare = controlShare(sides);
      pushEvent(state, {
        minute,
        type: 'red',
        teamId: side.team.teamId,
        playerId: player.id,
        text: state.detailed ? `红牌！${player.name} 被直接罚下，球队少打一人。` : undefined,
      });
    }
  }

  const attackingIndex = rand() < homeShare ? 0 : 1;
  const attacker = sides[attackingIndex];
  const defender = sides[1 - attackingIndex];

  const ratio = (attacker.rating.attack + 8) / (defender.rating.defense + 8);
  const opponentPress = (defender.tactics.pressing - 50) / 50;
  const supportFactor = attacker.isHome
    ? 1 + 0.05 * (((attacker.team.support ?? 60) - 60) / 60)
    : 1;
  const chance = clamp(
    BASE_CHANCE *
      Math.pow(ratio, 0.9) *
      (attacker.isHome ? 1.11 : 0.93) *
      supportFactor *
      attacker.mods.chance *
      (attacker.boosts.chance ?? 1) *
      (1 + 0.08 * opponentPress),
    CLAMP_MIN,
    CLAMP_MAX,
  );
  if (rand() >= chance) return;

  const opponentLine = (defender.tactics.lineHeight - 50) / 50;
  const kind = weightedPick(rand, [
    { item: 'longshot' as AttackKind, weight: 34 },
    { item: 'cross' as AttackKind, weight: 26 * attacker.mods.cross * (attacker.boosts.crossWeight ?? 1) },
    { item: 'through' as AttackKind, weight: 25 },
    { item: 'counter' as AttackKind, weight: 15 * attacker.mods.counter * (1 + 0.3 * opponentLine) },
    {
      item: 'setpiece' as AttackKind,
      weight: attacker.tactics.setPiece === 'far' ? 11 : attacker.tactics.setPiece === 'near' ? 10 : 7,
    },
    {
      item: 'penalty' as AttackKind,
      weight:
        0.9 *
        (state.conditions.referee === 'strict' ? 1.8 : state.conditions.referee === 'lenient' ? 0.5 : 1),
    },
  ]);
  const shooter = pickShooter(attacker.xi, rand);
  const assist = rand() < 0.72 ? pickAssist(attacker.xi, rand, shooter.id) : undefined;
  const keeper = keeperOf(defender.xi);

  let xg = BASE_XG[kind];
  xg *= Math.pow(ratio, 0.7);
  xg *= attacker.mods.xg;
  if (kind === 'counter') xg *= 1 + 0.2 * opponentLine;
  // 针对性备战的加成
  if (kind === 'through') xg *= attacker.boosts.throughXg ?? 1;
  else if (kind === 'longshot') xg *= attacker.boosts.longshotXg ?? 1;
  else if (kind === 'counter') xg *= attacker.boosts.counterXg ?? 1;
  else if (kind === 'setpiece') {
    xg *=
      attacker.tactics.setPiece === 'far'
        ? 1.12
        : attacker.tactics.setPiece === 'near'
          ? 1.08
          : 0.92;
  }
  xg *= attacker.boosts.xg ?? 1;
  xg *= defender.boosts.defenseXg ?? 1;
  xg *= Math.pow(shooter.attributes.finishing / 75, 0.45);
  xg *= Math.pow(75 / Math.max(1, keeper.attributes.positioning), 0.3);
  xg *= attacker.isHome ? 1.05 : 0.97;
  // 天气影响
  if (state.conditions.weather === 'rain') {
    xg *= kind === 'cross' ? 0.84 : 0.94;
  } else if (state.conditions.weather === 'wind') {
    xg *= kind === 'longshot' ? 0.88 : 0.96;
  } else if (state.conditions.weather === 'hot') {
    xg *= 0.97;
  }
  xg *= 0.9 + rand() * 0.2;
  // 点球：固定高概率，不受门将和射手属性影响
  if (kind === 'penalty') {
    xg = 0.76 * (attacker.isHome ? 1.02 : 0.98) * (0.95 + rand() * 0.1);
  }
  xg = clamp(xg, 0.02, 0.85);

  const controlled = state.controlledTeamId;
  if (
    controlled &&
    state.detailed &&
    state.decisionsLeft > 0 &&
    xg >= 0.09 &&
    minute > 5 &&
    minute < state.lastMinute - 2 &&
    (attacker.team.teamId === controlled || defender.team.teamId === controlled) &&
    rand() < state.decisionRate
  ) {
    state.decisionsLeft -= 1;
    state.pending = {
      minute,
      attackerIndex: attackingIndex as 0 | 1,
      kind,
      xg,
      side: attacker.team.teamId === controlled ? 'attack' : 'defend',
      shooterId: shooter.id,
      assistId: assist?.id,
      keeperId: keeper.id,
      shooterName: shooter.name,
      attackerName: attacker.team.teamName,
    };
    return;
  }

  resolveShot(state, minute, attackingIndex as 0 | 1, kind, shooter, assist, keeper, xg, rand);
}

/** 结算一次射门。临场指挥会先暂停，玩家选完策略后再回到这里。 */
function resolveShot(
  state: MatchState,
  minute: number,
  attackerIndex: 0 | 1,
  kind: AttackKind,
  shooter: Player,
  assist: Player | undefined,
  keeper: Player,
  xg: number,
  rand: () => number,
): void {
  const attacker = state.sides[attackerIndex];
  const defender = state.sides[1 - attackerIndex];

  attacker.shots += 1;
  attacker.xg += xg;

  const context: ShotContext = {
    minute,
    teamName: attacker.team.teamName,
    opponentName: defender.team.teamName,
    scorer: shooter.name,
    assist: assist?.name,
    keeper: keeper.name,
    kind,
  };

  const goal = rand() < xg;

  if (goal) {
    // VAR 介入：少量进球会被改判无效
    if (rand() < 0.035) {
      attacker.onTarget += 1;
      pushEvent(state, {
        minute,
        type: 'var',
        teamId: attacker.team.teamId,
        playerId: shooter.id,
        xg,
        text: state.detailed
          ? `VAR 介入：${shooter.name} 的进球因越位被判无效，比分不变！`
          : undefined,
      });
      return;
    }
    attacker.goals += 1;
    attacker.onTarget += 1;
    const scene = state.detailed ? buildScene(kind, rand, attacker.team.teamId, defender.team.teamId) : undefined;
    pushEvent(state, {
      minute,
      type: 'goal',
      teamId: attacker.team.teamId,
      playerId: shooter.id,
      assistId: assist?.id,
      xg,
      text: state.detailed
        ? goalText(context, rand, state.sides[0].goals, state.sides[1].goals)
        : undefined,
      scene,
    });
    return;
  }

  if (rand() < 0.55) {
    attacker.onTarget += 1;
    defender.saves += 1;
    const scene =
      state.detailed && xg >= 0.12
        ? buildScene(kind, rand, attacker.team.teamId, defender.team.teamId)
        : undefined;
    pushEvent(state, {
      minute,
      type: 'save',
      teamId: attacker.team.teamId,
      playerId: shooter.id,
      xg,
      text: state.detailed ? saveText(context, rand) : undefined,
      scene,
    });

    if (rand() < 0.28) {
      attacker.corners += 1;
      pushEvent(state, {
        minute,
        type: 'corner',
        teamId: attacker.team.teamId,
        text: state.detailed ? cornerText(context, rand) : undefined,
      });
    }
    return;
  }

  pushEvent(state, {
    minute,
    type: 'miss',
    teamId: attacker.team.teamId,
    playerId: shooter.id,
    xg,
    text: state.detailed ? missText(context, rand) : undefined,
  });
  if (rand() < 0.3) {
    attacker.corners += 1;
    pushEvent(state, {
      minute,
      type: 'corner',
      teamId: attacker.team.teamId,
      text: state.detailed ? cornerText(context, rand) : undefined,
    });
  }
}

/** 推进到指定分钟（含）。遇到临场指挥点会停下来。 */
export function playMinutes(state: MatchState, toMinute: number): void {
  const limit = Math.min(toMinute, state.lastMinute);
  for (let minute = state.minute + 1; minute <= limit; minute++) {
    state.minute = minute;
    simulateMinute(state, minute, state.rand);
    if (state.pending) return;
  }

  if (!state.halftimeDone && state.minute >= 45) {
    pushEvent(state, {
      minute: 45,
      type: 'halftime',
      text: halftimeText(
        state.sides[0].team.teamName,
        state.sides[1].team.teamName,
        state.sides[0].goals,
        state.sides[1].goals,
      ),
    });
    state.halftimeDone = true;
  }
}

/** 当前临场指挥可以选的策略。 */
export function decisionOptions(pending: PendingDecision): DecisionOption[] {
  if (pending.side === 'defend') {
    return [
      { id: 'hold', label: '回收落位', description: '这次射门质量 -30%，但把球权让给对手' },
      { id: 'press', label: '上抢逼抢', description: '40% 直接断球；失败则射门质量 -10%' },
      { id: 'offside', label: '造越位', description: '45% 直接断球；失败则送单刀（质量 +70%）' },
      { id: 'keeper', label: '门将出击', description: '55% 把射门质量压到 -40%；失败可能被吊射（+90%）' },
    ];
  }
  return [
    { id: 'normal', label: '按计划打', description: '保持原样' },
    { id: 'power', label: '强行攻门', description: '射门质量 +35%，但 15% 直接打飞' },
    { id: 'placed', label: '巧射', description: '射门质量 +15%，更稳' },
    { id: 'volley', label: '凌空抽射', description: '射门质量 +55%，但 30% 打偏' },
  ];
}

/** 玩家做完选择后，结算这次机会。 */
export function resolvePending(state: MatchState, choice: DecisionChoice): void {
  const pending = state.pending;
  if (!pending) return;
  state.pending = undefined;

  const attacker = state.sides[pending.attackerIndex];
  const defender = state.sides[1 - pending.attackerIndex];
  const shooter = attacker.xi.find((player) => player.id === pending.shooterId) ?? attacker.xi[0];
  const assist = pending.assistId
    ? attacker.xi.find((player) => player.id === pending.assistId)
    : undefined;
  const keeper = defender.xi.find((player) => player.id === pending.keeperId) ?? keeperOf(defender.xi);
  const rand = state.rand;
  let xg = pending.xg;

  if (pending.side === 'defend') {
    if (choice === 'hold') {
      xg *= 0.7;
    } else if (choice === 'press') {
      if (rand() < 0.4) {
        pushEvent(state, {
          minute: pending.minute,
          type: 'miss',
          teamId: attacker.team.teamId,
          text: '上抢成功！防守球员把球断了下来。',
        });
        return;
      }
      xg *= 0.9;
    } else if (choice === 'offside') {
      if (rand() < 0.45) {
        pushEvent(state, {
          minute: pending.minute,
          type: 'miss',
          teamId: attacker.team.teamId,
          text: '越位！边裁举旗，进攻被吹停。',
        });
        return;
      }
      xg *= 1.7;
    } else if (choice === 'keeper') {
      if (rand() < 0.55) {
        xg *= 0.6;
      } else if (rand() < 0.5) {
        xg *= 1.9;
      }
    }
  } else {
    if (choice === 'power') {
      if (rand() < 0.15) {
        pushEvent(state, {
          minute: pending.minute,
          type: 'miss',
          teamId: attacker.team.teamId,
          text: '强行攻门，球打高了。',
        });
        return;
      }
      xg *= 1.35;
    } else if (choice === 'placed') {
      xg *= 1.15;
    } else if (choice === 'volley') {
      if (rand() < 0.3) {
        pushEvent(state, {
          minute: pending.minute,
          type: 'miss',
          teamId: attacker.team.teamId,
          text: '凌空抽射，球打偏了。',
        });
        return;
      }
      xg *= 1.55;
    }
  }

  resolveShot(
    state,
    pending.minute,
    pending.attackerIndex,
    pending.kind,
    shooter,
    assist,
    keeper,
    clamp(xg, 0.02, 0.9),
    rand,
  );
}

/** 换人：把 outIds 对应的首发换成 inIds。已被换下的球员不能回场，每队最多 5 人。 */
export function applySubstitution(
  state: MatchState,
  teamId: string,
  outIds: string[],
  inIds: string[],
): boolean {
  const side = state.sides.find((item) => item.team.teamId === teamId);
  if (!side) return false;
  if (side.subsUsed >= 5) return false;

  const replaced: string[] = [];
  for (let index = 0; index < outIds.length; index++) {
    const outId = outIds[index];
    const inId = inIds[index];
    if (side.subbedOff.includes(outId)) continue;
    const slot = side.xi.findIndex((player) => player.id === outId);
    const incoming = side.team.players.find((player) => player.id === inId);
    if (slot < 0 || !incoming) continue;
    if (side.xi.some((player) => player.id === incoming.id)) continue;
    if (side.subbedOff.includes(incoming.id)) continue;
    side.xi[slot] = incoming;
    side.subbedOff.push(outId);
    side.subsUsed += 1;
    replaced.push(`${incoming.name} 替下 ${side.team.players.find((p) => p.id === outId)?.name ?? ''}`);
  }

  if (replaced.length === 0) return false;

  side.rating = rateXI(side.xi, side.tactics);
  state.homeShare = controlShare(state.sides);

  pushEvent(state, {
    minute: state.minute,
    type: 'substitution',
    teamId,
    text: `换人：${replaced.join('；')}。`,
  });
  return true;
}

/** 半场调整战术：重新计算修正系数与球队评分。 */
export function applyTactics(state: MatchState, teamId: string, tactics: Tactics): boolean {
  const side = state.sides.find((item) => item.team.teamId === teamId);
  if (!side) return false;
  side.tactics = tactics;
  side.mods = tacticalModifiers(tactics);
  side.rating = rateXI(side.xi, tactics);
  state.homeShare = controlShare(state.sides);
  return true;
}

/** 半场训话：临时叠加一组系数，立即影响下半场 */
export function applyTalk(state: MatchState, teamId: string, boosts: Partial<MatchBoosts>): boolean {
  const side = state.sides.find((item) => item.team.teamId === teamId);
  if (!side) return false;
  for (const [key, value] of Object.entries(boosts)) {
    const typed = key as keyof MatchBoosts;
    side.boosts[typed] = (side.boosts[typed] ?? 1) * (value as number);
  }
  return true;
}

/** 供界面显示的当前评分。 */
export function getRatings(state: MatchState): { attack: number; defense: number; control: number; goalkeeper: number }[] {
  return state.sides.map((side) => ({ ...side.rating }));
}

export function getStats(state: MatchState): MatchStats {
  const home = Math.round(state.homeShare * 100);
  return {
    possession: [home, 100 - home],
    shots: [state.sides[0].shots, state.sides[1].shots],
    onTarget: [state.sides[0].onTarget, state.sides[1].onTarget],
    xg: [state.sides[0].xg, state.sides[1].xg],
    corners: [state.sides[0].corners, state.sides[1].corners],
    cards: [state.sides[0].cards, state.sides[1].cards],
    saves: [state.sides[0].saves, state.sides[1].saves],
  };
}

export function finishMatch(state: MatchState): DetailedMatch {
  if (!state.finished) {
    state.finished = true;
    pushEvent(state, {
      minute: state.lastMinute,
      type: 'fulltime',
      text: fulltimeText(
        state.sides[0].team.teamName,
        state.sides[1].team.teamName,
        state.sides[0].goals,
        state.sides[1].goals,
      ),
    });
  }

  const events = [...state.events].sort((a, b) => a.minute - b.minute);

  return {
    homeId: state.sides[0].team.teamId,
    awayId: state.sides[1].team.teamId,
    homeGoals: state.sides[0].goals,
    awayGoals: state.sides[1].goals,
    events,
    stats: getStats(state),
    lineups: {
      home: state.sides[0].xi.map((player) => player.id),
      away: state.sides[1].xi.map((player) => player.id),
    },
  };
}

/** 一次性打完（批量模拟、CLI 用）。 */
export function simulateDetailedMatch(
  home: SimTeam,
  away: SimTeam,
  rand: () => number,
  detailed = true,
  conditions?: MatchConditions,
): DetailedMatch {
  const state = createMatch(home, away, rand, detailed, undefined, 0.35, undefined, conditions);
  playMinutes(state, state.lastMinute);
  return finishMatch(state);
}
