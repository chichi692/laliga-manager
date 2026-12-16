import type { Team } from './types.ts';
import type { MatchBoosts } from '../engine/match-sim.ts';
import { seededRandom } from './rng.ts';

/**
 * Roguelike 模式的数据层。
 *
 * 设计目标：每张卡都有代价，玩家要在进攻、防守、赌博之间取舍；
 * 10 场一局，第 10 场是 Boss，输 3 场出局。
 */

export type RogueCardTag = 'attack' | 'defense' | 'gamble' | 'curse';

export interface RogueCard {
  id: string;
  name: string;
  /** 正面效果 */
  description: string;
  /** 代价（没有就是纯收益，通常更贵） */
  downside?: string;
  tag: RogueCardTag;
  price: number;
  boosts?: Partial<MatchBoosts>;
}

export const ROGUE_CARDS: RogueCard[] = [
  {
    id: 'counter',
    name: '反击号角',
    description: '反击 xG +30%',
    downside: '阵地进攻次数 −4%',
    tag: 'attack',
    price: 40,
    boosts: { counterXg: 1.3, chance: 0.96 },
  },
  {
    id: 'cross',
    name: '边路风暴',
    description: '传中权重 +30%',
    downside: '直塞 xG −10%',
    tag: 'attack',
    price: 35,
    boosts: { crossWeight: 1.3, throughXg: 0.9 },
  },
  {
    id: 'longshot',
    name: '远射大师',
    description: '远射 xG +50%',
    downside: '所有射门 xG −5%',
    tag: 'attack',
    price: 40,
    boosts: { longshotXg: 1.5, xg: 0.95 },
  },
  {
    id: 'through',
    name: '直塞手术刀',
    description: '直塞 xG +35%',
    downside: '传中权重 −10%',
    tag: 'attack',
    price: 40,
    boosts: { throughXg: 1.35, crossWeight: 0.9 },
  },
  {
    id: 'finisher',
    name: '终结者',
    description: '所有射门 xG +10%',
    downside: '进攻次数 −5%',
    tag: 'attack',
    price: 45,
    boosts: { xg: 1.1, chance: 0.95 },
  },
  {
    id: 'wall',
    name: '铁桶阵',
    description: '对手 xG −18%',
    downside: '自己 xG −8%',
    tag: 'defense',
    price: 40,
    boosts: { defenseXg: 0.82, xg: 0.92 },
  },
  {
    id: 'midfield',
    name: '中场绞肉机',
    description: '对手 xG −10%',
    downside: '进攻次数 −4%',
    tag: 'defense',
    price: 35,
    boosts: { defenseXg: 0.9, chance: 0.96 },
  },
  {
    id: 'allin',
    name: '全线压上',
    description: '所有射门 xG +18%',
    downside: '对手 xG +14%',
    tag: 'gamble',
    price: 45,
    boosts: { xg: 1.18, defenseXg: 1.14 },
  },
  {
    id: 'press',
    name: '高压引擎',
    description: '进攻次数 +10%',
    downside: '对手 xG +6%',
    tag: 'gamble',
    price: 40,
    boosts: { chance: 1.1, defenseXg: 1.06 },
  },
  {
    id: 'gambler',
    name: '赌徒条款',
    description: '所有射门 xG +30%',
    downside: '对手 xG +20%',
    tag: 'gamble',
    price: 50,
    boosts: { xg: 1.3, defenseXg: 1.2 },
  },
  {
    id: 'injury',
    name: '伤病潮',
    description: '所有射门 xG +25%',
    downside: '对手 xG +25%',
    tag: 'curse',
    price: 0,
    boosts: { xg: 1.25, defenseXg: 1.25 },
  },
];

export function cardById(id: string): RogueCard | undefined {
  return ROGUE_CARDS.find((card) => card.id === id);
}

export function aggregateBoosts(cardIds: string[]): MatchBoosts {
  const result: MatchBoosts = {};
  for (const id of cardIds) {
    const card = cardById(id);
    if (!card?.boosts) continue;
    for (const [key, value] of Object.entries(card.boosts)) {
      const typed = key as keyof MatchBoosts;
      result[typed] = (result[typed] ?? 1) * (value as number);
    }
  }
  return result;
}

/** 三选一：优先给还没拿过的卡；可指定是否放出诅咒卡 */
export function draftCards(
  rand: () => number,
  owned: string[],
  count = 3,
  allowCurse = false,
): RogueCard[] {
  const pool = ROGUE_CARDS.filter((card) => (allowCurse ? true : card.tag !== 'curse'));
  const fresh = pool.filter((card) => !owned.includes(card.id));
  const source = fresh.length >= count ? fresh : pool;
  const picked: RogueCard[] = [];
  const used = new Set<string>();
  let guard = 0;

  while (picked.length < count && guard++ < 100) {
    const card = source[Math.floor(rand() * source.length)];
    if (!card) continue;
    if (used.has(card.id)) continue;
    picked.push(card);
    used.add(card.id);
  }
  return picked;
}

/** 商店：随机 3 张非诅咒卡 */
export function shopStock(rand: () => number): RogueCard[] {
  const pool = ROGUE_CARDS.filter((card) => card.tag !== 'curse');
  const picked: RogueCard[] = [];
  const used = new Set<string>();
  let guard = 0;
  while (picked.length < 3 && guard++ < 100) {
    const card = pool[Math.floor(rand() * pool.length)];
    if (!card || used.has(card.id)) continue;
    picked.push(card);
    used.add(card.id);
  }
  return picked;
}

/** 对手按强度递增，第 10 场是联赛最强队（Boss） */
export function opponentFor(
  stage: number,
  seed: number,
  leagueTeams: Team[],
  ownId: string,
  boss = false,
): { teamId: string; home: boolean } {
  const others = leagueTeams
    .filter((team) => team.id !== ownId)
    .sort((a, b) => a.strength - b.strength);
  if (others.length === 0) return { teamId: ownId, home: true };

  if (boss) return { teamId: others[others.length - 1].id, home: true };

  const rand = seededRandom(`rogue-opp:${seed}:${stage}`);
  const ratio = Math.min(1, Math.max(0, (stage - 1) / 9));
  const base = Math.floor(ratio * (others.length - 1));
  const index = Math.min(others.length - 1, Math.max(0, base + (rand() < 0.5 ? 0 : 1)));
  return { teamId: others[index].id, home: stage % 2 === 0 };
}

/** 一局得分：胜场为主，进度和剩余资金为辅 */
export function runScore(wins: number, draws: number, stage: number, credits: number): number {
  return wins * 3 + draws + stage + Math.floor(credits / 10);
}
