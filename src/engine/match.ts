import type { MatchResult, Player, Position } from '../domain/types.ts';
import { samplePoisson } from '../domain/rng.ts';
import { FORMATION_433, positionFit } from '../data/positions.ts';
import { DEFAULT_TACTICS, FORMATIONS, tacticalModifiers } from '../domain/tactics.ts';
import type { Tactics } from '../domain/tactics.ts';

/**
 * 比赛引擎（M0 版）：把两队首发摊成“进攻/防守/门将”三个数值，
 * 再用泊松分布抽样比分。目的不是模拟细节，而是先跑出可信的联赛数据。
 *
 * M1 会把它换成“控球 → 推进 → 射门”的分段判定，并产出事件流。
 */

export interface TeamRating {
  attack: number;
  defense: number;
  goalkeeper: number;
  /** 中场控制力：决定球权和进攻次数 */
  control: number;
}

/** 按阵型槽位选首发：位置适配度 × 综合评分，取最优且不重复。 */
export function pickBestXI(players: Player[], slots: Position[] = FORMATION_433): Player[] {
  const used = new Set<string>();
  const xi: Player[] = [];

  for (const slot of slots) {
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
      used.add(best.id);
      xi.push(best);
    }
  }

  // 兜底：槽位不足时用剩下最好的球员补满
  const rest = players.filter((player) => !used.has(player.id)).sort((a, b) => b.overall - a.overall);
  for (const player of rest) {
    if (xi.length >= slots.length) break;
    xi.push(player);
  }
  return xi;
}

function averageBy(xi: Player[], weights: Record<string, number>, fits: number[]): number {
  let sum = 0;
  let total = 0;
  xi.forEach((player, index) => {
    let value = 0;
    let playerTotal = 0;
    for (const [key, weight] of Object.entries(weights)) {
      value += player.attributes[key as keyof Player['attributes']] * weight;
      playerTotal += weight;
    }
    sum += (value / playerTotal) * (fits[index] ?? 1);
    total += 1;
  });
  return sum / Math.max(1, total);
}

const ATTACK_WEIGHTS = { finishing: 30, technique: 15, passing: 15, pace: 15, vision: 15, positioning: 10 };
const DEFENSE_WEIGHTS = { defending: 30, positioning: 20, strength: 15, decisions: 15, pace: 10, stamina: 10 };
const CONTROL_WEIGHTS = { passing: 30, vision: 25, technique: 15, stamina: 15, decisions: 15 };

/** 按一支已经确定的首发阵容算球队评分（换人后重新调用）。 */
export function rateXI(xi: Player[], tactics?: Tactics): TeamRating {
  const chosen = tactics ?? DEFAULT_TACTICS;
  const mods = tacticalModifiers(chosen);
  const slots = FORMATIONS[chosen.formation].slots;

  // 每个槽位按“位置适配度”打折：客串球员的实际贡献会明显下降
  const fits = xi.map((player, index) => positionFit(slots[index] ?? player.position, player.position));

  let goalkeeper: Player | undefined;
  let goalkeeperFit = 1;
  const outfield: Player[] = [];
  const outfieldFits: number[] = [];

  xi.forEach((player, index) => {
    if (slots[index] === 'GK') {
      goalkeeper = player;
      goalkeeperFit = fits[index];
    } else {
      outfield.push(player);
      outfieldFits.push(fits[index]);
    }
  });

  const defense = averageBy(outfield, DEFENSE_WEIGHTS, outfieldFits);
  const gk = goalkeeper ? goalkeeper.overall * goalkeeperFit : 55;

  return {
    attack: averageBy(outfield, ATTACK_WEIGHTS, outfieldFits) * mods.attack,
    defense: (defense * 0.85 + gk * 0.15) * mods.defense,
    goalkeeper: gk,
    control: averageBy(outfield, CONTROL_WEIGHTS, outfieldFits) * mods.control,
  };
}

export function rateTeam(players: Player[], tactics?: Tactics): TeamRating {
  const chosen = tactics ?? DEFAULT_TACTICS;
  const xi = pickBestXI(players, FORMATIONS[chosen.formation].slots);
  return rateXI(xi, chosen);
}

/**
 * 期望进球：
 *  - 以联赛均值 1.25 为原点
 *  - 进攻/防守比的高次幂放大强弱差（指数越大，冷门越少）
 *  - 主场加成 / 客场折损
 */
const LEAGUE_GOALS_PER_TEAM = 1.25;
const STRENGTH_EXPONENT = 3.0;
const HOME_BOOST = 1.17;
const AWAY_DAMP = 0.89;
const SMOOTH = 8;

export function expectedGoals(attack: number, opponentDefense: number, isHome: boolean): number {
  const ratio = (attack + SMOOTH) / (opponentDefense + SMOOTH);
  return LEAGUE_GOALS_PER_TEAM * (isHome ? HOME_BOOST : AWAY_DAMP) * Math.pow(ratio, STRENGTH_EXPONENT);
}

/** 进球者权重：前锋天然更容易进球。 */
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
  return (a.finishing * 1.0 + a.positioning * 0.5 + a.technique * 0.2) * bonus[player.position];
}

function pickScorer(xi: Player[], rand: () => number): Player {
  const weighted = xi
    .filter((player) => player.position !== 'GK')
    .map((player) => ({ player, weight: scoringWeight(player) }));
  const total = weighted.reduce((sum, entry) => sum + entry.weight, 0);
  let ticket = rand() * total;
  for (const entry of weighted) {
    ticket -= entry.weight;
    if (ticket <= 0) return entry.player;
  }
  return weighted[weighted.length - 1].player;
}

export function simulateMatch(
  home: { teamId: string; players: Player[] },
  away: { teamId: string; players: Player[] },
  round: number,
  rand: () => number,
): MatchResult {
  const homeRating = rateTeam(home.players);
  const awayRating = rateTeam(away.players);

  const homeXg = expectedGoals(homeRating.attack, awayRating.defense, true);
  const awayXg = expectedGoals(awayRating.attack, homeRating.defense, false);

  const homeGoals = samplePoisson(rand, homeXg);
  const awayGoals = samplePoisson(rand, awayXg);

  const homeXI = pickBestXI(home.players);
  const awayXI = pickBestXI(away.players);

  const scorers: MatchResult['scorers'] = [];
  for (let i = 0; i < homeGoals; i++) {
    const player = pickScorer(homeXI, rand);
    scorers.push({ playerId: player.id, teamId: home.teamId, minute: Math.floor(rand() * 90) + 1 });
  }
  for (let i = 0; i < awayGoals; i++) {
    const player = pickScorer(awayXI, rand);
    scorers.push({ playerId: player.id, teamId: away.teamId, minute: Math.floor(rand() * 90) + 1 });
  }
  scorers.sort((a, b) => a.minute - b.minute);

  return {
    round,
    homeId: home.teamId,
    awayId: away.teamId,
    homeGoals,
    awayGoals,
    homeXg,
    awayXg,
    scorers,
  };
}
