import type { Team } from './types.ts';
import type { MatchBoosts } from '../engine/match-sim.ts';
import { seededRandom } from './rng.ts';

/**
 * Roguelike 模式：10 场一局，赢一场抽一张强化卡，卡片叠加。
 *
 * 卡片只改比赛引擎里的加成，不改球员数据，所以规则简单、组合直观。
 */

export interface RogueCard {
  id: string;
  name: string;
  description: string;
  boosts?: Partial<MatchBoosts>;
}

export const ROGUE_CARDS: RogueCard[] = [
  { id: 'counter', name: '反击号角', description: '反击 xG +25%', boosts: { counterXg: 1.25 } },
  { id: 'cross', name: '边路风暴', description: '传中权重 +30%', boosts: { crossWeight: 1.3 } },
  { id: 'longshot', name: '远射大师', description: '远射 xG +40%', boosts: { longshotXg: 1.4 } },
  { id: 'through', name: '直塞手术刀', description: '直塞 xG +30%', boosts: { throughXg: 1.3 } },
  { id: 'press', name: '高压引擎', description: '进攻次数 +8%', boosts: { chance: 1.08 } },
  { id: 'wall', name: '铁桶阵', description: '对手 xG −12%', boosts: { defenseXg: 0.88 } },
  { id: 'finisher', name: '终结者', description: '所有射门 xG +8%', boosts: { xg: 1.08 } },
];

export function aggregateBoosts(cardIds: string[]): MatchBoosts {
  const result: MatchBoosts = {};
  for (const id of cardIds) {
    const card = ROGUE_CARDS.find((item) => item.id === id);
    if (!card?.boosts) continue;
    for (const [key, value] of Object.entries(card.boosts)) {
      const typed = key as keyof MatchBoosts;
      result[typed] = (result[typed] ?? 1) * (value as number);
    }
  }
  return result;
}

/** 三选一：优先给还没拿过的卡；拿完了才允许重复 */
export function draftCards(rand: () => number, owned: string[], count = 3): RogueCard[] {
  const fresh = ROGUE_CARDS.filter((card) => !owned.includes(card.id));
  const pool = fresh.length >= count ? fresh : ROGUE_CARDS;
  const picked: RogueCard[] = [];
  const used = new Set<string>();
  let guard = 0;

  while (picked.length < count && guard++ < 100) {
    const card = pool[Math.floor(rand() * pool.length)];
    if (!card) continue;
    if (fresh.length >= count && used.has(card.id)) continue;
    picked.push(card);
    used.add(card.id);
  }
  return picked;
}

/** 对手按强度递增，主客场交替 */
export function opponentFor(
  stage: number,
  seed: number,
  leagueTeams: Team[],
  ownId: string,
): { teamId: string; home: boolean } {
  const others = leagueTeams
    .filter((team) => team.id !== ownId)
    .sort((a, b) => a.strength - b.strength);
  if (others.length === 0) return { teamId: ownId, home: true };

  const rand = seededRandom(`rogue-opp:${seed}:${stage}`);
  const base = Math.floor((stage / 10) * (others.length - 1));
  const index = Math.min(others.length - 1, Math.max(0, base + (rand() < 0.5 ? 0 : 1)));
  return { teamId: others[index].id, home: stage % 2 === 0 };
}
