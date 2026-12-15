import type { AttributeKey, Attributes, Player, Team } from '../domain/types.ts';
import { ATTRIBUTE_KEYS } from '../domain/types.ts';
import { clamp, seededRandom } from '../domain/rng.ts';
import { ATTRIBUTE_PROFILE, OVERALL_WEIGHTS } from './positions.ts';
import { TEAMS } from './teams.ts';
import { ALL_TEAMS } from './leagues.ts';
import { SQUADS } from './squads.ts';
import { generateSquad } from './generated-squads.ts';
import { REAL_PLAYERS } from './real-ratings.ts';
import type { PlayerOverride } from './real-ratings.ts';

/**
 * 属性生成：把“真实名单 + 俱乐部强度”变成可计算的球员。
 *
 * 三步：
 * 1. 按俱乐部强度、名单顺序、位置、年龄生成基础属性
 * 2. 归一化：把全队首发平均拉到 club strength，保证强弱尺子一致
 * 3. 叠加真实数据（REAL_PLAYERS），只覆盖写明的球队和球员
 *
 * 生成结果由 队名+姓名 决定：同一份名单永远得到同一批属性，不落盘也不漂移。
 */

/** 名单里的先后顺序 → 实力加成。核心明显更强，替补拉开档次。 */
function roleBonus(index: number): number {
  if (index < 2) return 5;
  if (index < 11) return 1;
  if (index < 15) return -2.5;
  if (index < 19) return -4.5;
  return -7;
}

/** 年龄曲线：24-29 岁是巅峰，过 31 开始明显下滑。 */
function ageCurve(age: number): number {
  if (age <= 21) return (age - 21) * 0.9;
  if (age >= 31) return -(age - 31) * 0.9;
  return 0;
}

export function weightedOverall(position: Player['position'], attributes: Attributes): number {
  const weights = OVERALL_WEIGHTS[position];
  let sum = 0;
  let total = 0;
  for (const key of ATTRIBUTE_KEYS) {
    const weight = weights[key] ?? 0;
    if (weight === 0) continue;
    sum += attributes[key] * weight;
    total += weight;
  }
  return total === 0 ? 0 : sum / total;
}

export function buildPlayer(team: Team, seed: [string, Player['position'], number], index: number): Player {
  const [name, position, age] = seed;
  const rand = seededRandom(`${team.id}:${name}`);

  const base = team.strength + roleBonus(index) + ageCurve(age) + (rand() * 6 - 3);

  const attributes = {} as Attributes;
  for (const key of ATTRIBUTE_KEYS) {
    const profile = ATTRIBUTE_PROFILE[position][key];
    const noise = rand() * 8 - 4;
    attributes[key] = Math.round(clamp(base + profile + noise, 30, 95));
  }

  return {
    id: `${team.id}:${index}`,
    name,
    position,
    age,
    teamId: team.id,
    attributes,
    overall: Math.round(weightedOverall(position, attributes)),
  };
}

/**
 * 归一化：把全队最高的 11 个球员平均分拉到 club strength。
 * 不做这一步，生成出来的球员会比俱乐部强度高 3 分左右，
 * 和手写的真实数据对不上。
 */
function normalizeSquad(players: Player[], strength: number): void {
  const top = [...players].sort((a, b) => b.overall - a.overall).slice(0, 11);
  const average = top.reduce((sum, player) => sum + player.overall, 0) / top.length;
  const delta = strength - average;
  if (Math.abs(delta) < 0.1) return;

  for (const player of players) {
    for (const key of ATTRIBUTE_KEYS) {
      player.attributes[key] = Math.round(clamp(player.attributes[key] + delta, 30, 99));
    }
    player.overall = Math.round(weightedOverall(player.position, player.attributes));
  }
}

/**
 * 把球员总分强拉到目标值：只调整没有被点名覆盖的属性，
 * 这样“姆巴佩速度 95”不会因为总分校正被改掉。
 */
function forceOverall(player: Player, target: number, locked: Set<AttributeKey>): void {
  const goal = clamp(target, 30, 96);
  const weights = OVERALL_WEIGHTS[player.position];

  for (let iteration = 0; iteration < 20; iteration++) {
    const current = weightedOverall(player.position, player.attributes);
    const delta = goal - current;
    if (Math.abs(delta) < 0.25) break;

    let unlockedWeight = 0;
    let totalWeight = 0;
    for (const key of ATTRIBUTE_KEYS) {
      const weight = weights[key] ?? 0;
      totalWeight += weight;
      if (!locked.has(key)) unlockedWeight += weight;
    }
    if (unlockedWeight === 0) break;

    const shift = (delta * totalWeight) / unlockedWeight;
    for (const key of ATTRIBUTE_KEYS) {
      if (locked.has(key)) continue;
      player.attributes[key] = clamp(player.attributes[key] + shift, 30, 99);
    }
  }
}

function applyOverride(player: Player, override: PlayerOverride): void {
  const locked = new Set<AttributeKey>();
  if (override.attributes) {
    for (const key of Object.keys(override.attributes) as AttributeKey[]) {
      const value = override.attributes[key];
      if (typeof value !== 'number') continue;
      player.attributes[key] = clamp(value, 30, 99);
      locked.add(key);
    }
  }
  if (typeof override.overall === 'number') {
    forceOverall(player, override.overall, locked);
  }
  // 校正过程会产生小数，统一取整，避免界面出现 89.66666666666667
  for (const key of ATTRIBUTE_KEYS) {
    player.attributes[key] = Math.round(player.attributes[key]);
  }
  player.overall = Math.round(weightedOverall(player.position, player.attributes));
}

/** 真实名单太薄时，用该联赛的生成名单补到至少 20 人，保证能轮换。 */
function fillSquad(team: Team, seeds: ReturnType<typeof generateSquad>): ReturnType<typeof generateSquad> {
  if (seeds.length >= 20) return seeds;
  const existing = new Set(seeds.map((seed) => seed[0]));
  const pool = generateSquad(team).filter((seed) => !existing.has(seed[0]));
  const result = [...seeds];
  for (const extra of pool) {
    if (result.length >= 20) break;
    result.push(extra);
  }
  return result;
}

export function buildSquad(team: Team): Player[] {
  // 有真实名单用真实的，没有就用生成名单，保证 96 队都能跑
  const seeds = fillSquad(team, SQUADS[team.id] ?? generateSquad(team));
  if (!seeds || seeds.length === 0) {
    throw new Error(`缺少名单：${team.id}（${team.name}）`);
  }

  const players = seeds.map((seed, index) => buildPlayer(team, seed, index));
  normalizeSquad(players, team.strength);

  const overrides = REAL_PLAYERS[team.id];
  if (overrides) {
    for (const player of players) {
      const override = overrides[player.name];
      if (override) applyOverride(player, override);
    }
  }

  return players;
}

/** 默认联赛（西甲） */
export function buildLeague(): { team: Team; players: Player[] }[] {
  return TEAMS.map((team) => ({ team, players: buildSquad(team) }));
}

/** 五大联赛全部 96 队 */
export function buildWorld(): { team: Team; players: Player[] }[] {
  return ALL_TEAMS.map((team) => ({ team, players: buildSquad(team) }));
}
