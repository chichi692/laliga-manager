import type { Player } from './types.ts';
import type { MatchBoosts } from '../engine/match-sim.ts';

/**
 * 针对性备战。
 *
 * 球探报告不是“必对”：每条只有 70% 概率是真弱点。
 * 针对指令只有命中真实弱点才产生加成，所以这是一次信息博弈。
 */

export interface PrepBoosts extends MatchBoosts {}

export const WEAKNESS_LABELS: Record<string, string> = {
  'attack-left': '对方右后卫回防偏慢，可以强打左路',
  'attack-right': '对方左后卫回防偏慢，可以强打右路',
  'long-shot': '对方门将站位一般，可以多打远射',
  cross: '对方中卫防空一般，可以多传中',
  press: '对方后场出球不稳，可以高位逼抢',
  through: '对方中卫转身偏慢，可以多打直塞',
};

export const INSTRUCTION_OPTIONS: { id: string; label: string }[] = [
  { id: 'attack-left', label: '强打左路' },
  { id: 'attack-right', label: '强打右路' },
  { id: 'cross', label: '多传中' },
  { id: 'long-shot', label: '多打远射' },
  { id: 'press', label: '高位逼抢' },
  { id: 'through', label: '多打直塞' },
];

function avgAttr(players: Player[], key: keyof Player['attributes']): number {
  if (players.length === 0) return 70;
  return players.reduce((sum, player) => sum + player.attributes[key], 0) / players.length;
}

/** 从对手首发里算出最真实的两个弱点 */
export function weaknessesFromXI(xi: Player[]): string[] {
  const lb = xi.find((player) => player.position === 'LB');
  const rb = xi.find((player) => player.position === 'RB');
  const gk = xi.find((player) => player.position === 'GK');
  const cbs = xi.filter((player) => player.position === 'CB');
  const mids = xi.filter(
    (player) => player.position === 'DM' || player.position === 'CM' || player.position === 'AM',
  );

  const scores = [
    { id: 'attack-left', value: 100 - (rb?.overall ?? 70) },
    { id: 'attack-right', value: 100 - (lb?.overall ?? 70) },
    { id: 'long-shot', value: 100 - (gk?.attributes.positioning ?? 70) },
    { id: 'cross', value: 100 - (avgAttr(cbs, 'strength') + avgAttr(cbs, 'positioning')) / 2 },
    { id: 'press', value: 100 - avgAttr(mids, 'passing') },
    { id: 'through', value: 100 - avgAttr(cbs, 'pace') },
  ];
  scores.sort((a, b) => b.value - a.value);
  return scores.slice(0, 2).map((entry) => entry.id);
}

/** 球探报告：默认两条、每条 70% 为真；提前派分析师可以提升准确率和条数 */
export function scoutReport(
  rand: () => number,
  real: string[],
  accuracy = 0.7,
  count = 2,
): { id: string; real: boolean }[] {
  const report: { id: string; real: boolean }[] = [];
  for (let i = 0; i < count; i++) {
    if (rand() < accuracy) {
      const candidates = real.filter((id) => !report.some((entry) => entry.id === id));
      if (candidates.length === 0) continue;
      report.push({ id: candidates[Math.floor(rand() * candidates.length)], real: true });
    } else {
      const fakes = INSTRUCTION_OPTIONS.map((option) => option.id).filter(
        (id) => !real.includes(id) && !report.some((entry) => entry.id === id),
      );
      if (fakes.length === 0) continue;
      report.push({ id: fakes[Math.floor(rand() * fakes.length)], real: false });
    }
  }
  return report;
}

/** 只有命中真实弱点的指令才有加成 */
export function boostsFromPicks(picks: string[], real: string[]): PrepBoosts {
  const boosts: PrepBoosts = {};
  for (const pick of picks) {
    if (!real.includes(pick)) continue;
    if (pick === 'attack-left' || pick === 'attack-right') {
      boosts.crossWeight = (boosts.crossWeight ?? 1) * 1.15;
    } else if (pick === 'cross') {
      boosts.crossWeight = (boosts.crossWeight ?? 1) * 1.25;
    } else if (pick === 'long-shot') {
      boosts.longshotXg = 1.4;
    } else if (pick === 'press') {
      boosts.chance = 1.08;
    } else if (pick === 'through') {
      boosts.throughXg = 1.25;
    }
  }
  return boosts;
}
