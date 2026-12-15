import type { AttributeKey, Position } from '../domain/types.ts';

/**
 * 位置权重表：决定“这个位置哪些能力重要”。
 * 综合评分 = 加权平均，所以每行四个数字不求总和为 1，代码会归一化。
 *
 * 这张表是中量偏硬核的核心配置之一：
 * 调它就能改变“什么样的球员该被安排在什么位置”。
 */
export const OVERALL_WEIGHTS: Record<Position, Partial<Record<AttributeKey, number>>> = {
  GK: { positioning: 30, decisions: 25, strength: 15, technique: 10, passing: 10, stamina: 5, pace: 5 },
  CB: { defending: 30, strength: 20, positioning: 20, decisions: 12, pace: 10, stamina: 8 },
  LB: { defending: 22, pace: 18, stamina: 16, passing: 14, positioning: 12, decisions: 10, technique: 8 },
  RB: { defending: 22, pace: 18, stamina: 16, passing: 14, positioning: 12, decisions: 10, technique: 8 },
  DM: { defending: 24, passing: 18, positioning: 18, stamina: 12, decisions: 12, strength: 8, technique: 8 },
  CM: { passing: 22, vision: 18, technique: 14, stamina: 14, decisions: 12, defending: 10, positioning: 10 },
  AM: { vision: 20, technique: 19, passing: 18, finishing: 13, decisions: 12, positioning: 10, pace: 8 },
  LW: { pace: 22, technique: 20, passing: 15, finishing: 14, positioning: 12, vision: 9, decisions: 8 },
  RW: { pace: 22, technique: 20, passing: 15, finishing: 14, positioning: 12, vision: 9, decisions: 8 },
  ST: { finishing: 30, positioning: 20, pace: 16, technique: 10, strength: 10, decisions: 8, vision: 6 },
};

/**
 * 属性偏移：同一个“水平”的球员，不同位置会长成不同样子。
 * 例如中卫力量高、速度慢；边锋速度高、防守差。
 */
export const ATTRIBUTE_PROFILE: Record<Position, Record<AttributeKey, number>> = {
  GK: { pace: -12, strength: 2, stamina: -6, technique: -10, passing: -15, finishing: -30, defending: -10, positioning: 8, vision: -12, decisions: 6 },
  CB: { pace: -8, strength: 8, stamina: 2, technique: -6, passing: -6, finishing: -18, defending: 12, positioning: 7, vision: -6, decisions: 4 },
  LB: { pace: 6, strength: -2, stamina: 6, technique: 2, passing: 2, finishing: -8, defending: 4, positioning: 0, vision: 0, decisions: 0 },
  RB: { pace: 6, strength: -2, stamina: 6, technique: 2, passing: 2, finishing: -8, defending: 4, positioning: 0, vision: 0, decisions: 0 },
  DM: { pace: -4, strength: 4, stamina: 5, technique: 0, passing: 4, finishing: -10, defending: 8, positioning: 4, vision: 2, decisions: 3 },
  CM: { pace: -2, strength: -2, stamina: 4, technique: 4, passing: 6, finishing: -4, defending: 0, positioning: 0, vision: 5, decisions: 3 },
  AM: { pace: 2, strength: -4, stamina: -2, technique: 6, passing: 5, finishing: 3, defending: -6, positioning: 2, vision: 7, decisions: 2 },
  LW: { pace: 8, strength: -5, stamina: 2, technique: 5, passing: 2, finishing: 3, defending: -8, positioning: 0, vision: 2, decisions: 0 },
  RW: { pace: 8, strength: -5, stamina: 2, technique: 5, passing: 2, finishing: 3, defending: -8, positioning: 0, vision: 2, decisions: 0 },
  ST: { pace: 4, strength: 2, stamina: 0, technique: 2, passing: -4, finishing: 10, defending: -12, positioning: 6, vision: -2, decisions: 2 },
};

export type PositionGroup = 'GK' | 'DEF' | 'MID' | 'ATT';

export const POSITION_GROUP: Record<Position, PositionGroup> = {
  GK: 'GK',
  CB: 'DEF',
  LB: 'DEF',
  RB: 'DEF',
  DM: 'MID',
  CM: 'MID',
  AM: 'MID',
  LW: 'ATT',
  RW: 'ATT',
  ST: 'ATT',
};

/** 相邻位置：客串能踢，但明显打折 */
const ADJACENT: Record<Position, Position[]> = {
  GK: [],
  CB: ['LB', 'RB', 'DM'],
  LB: ['CB', 'RB', 'LW', 'DM'],
  RB: ['CB', 'LB', 'RW', 'DM'],
  DM: ['CB', 'CM', 'LB', 'RB'],
  CM: ['DM', 'AM'],
  AM: ['CM', 'LW', 'RW', 'ST'],
  LW: ['RW', 'ST', 'AM', 'LB'],
  RW: ['LW', 'ST', 'AM', 'RB'],
  ST: ['LW', 'RW', 'AM'],
};

/**
 * 位置适配度。
 * - 本职 100%
 * - 同组（如 CB↔LB）84%
 * - 相邻位置（如 CB↔DM）70%
 * - 跨组（如 CB 打 ST）52%
 * - 门将/非门将互换 10%
 */
export function positionFit(slot: Position, actual: Position): number {
  if (slot === actual) return 1;
  if (slot === 'GK' || actual === 'GK') return 0.1;
  if (POSITION_GROUP[slot] === POSITION_GROUP[actual]) return 0.84;
  if (ADJACENT[slot]?.includes(actual)) return 0.7;
  return 0.52;
}

/** 球员打某个槽位时的有效能力（界面展示用） */
export function effectiveOverall(overall: number, slot: Position, actual: Position): number {
  return Math.round(overall * positionFit(slot, actual));
}

/** 4-3-3 的槽位顺序，供首发选择使用。 */
export const FORMATION_433: Position[] = ['GK', 'RB', 'CB', 'CB', 'LB', 'DM', 'CM', 'CM', 'RW', 'ST', 'LW'];
